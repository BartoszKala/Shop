using ShopService.Application.Abstractions;
using ShopService.Application.Common;
using ShopService.Application.Contracts;
using ShopService.Domain;
using ShopService.Domain.Common;
using ShopService.Domain.Entities;

namespace ShopService.Application.Services;

public sealed class OrderService(
    IOrderRepository orders,
    IProductRepository products,
    IDiscountCodeRepository discountCodes,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Składa zamówienie. Z kluczem idempotencji ponowne wysłanie (podwójne kliknięcie, zerwane połączenie)
    /// zwraca istniejące zamówienie zamiast tworzyć drugie.
    /// </summary>
    public Task<Result<PlacedOrder>> PlaceAsync(PlaceOrderRequest request, string? idempotencyKey, CancellationToken ct) =>
        PlaceCoreAsync(request, currentUser.Email, idempotencyKey, Money.Zero, adminDiscountReason: null, ct);

    public async Task<Result<OrderPreviewResponse>> PreviewAsync(OrderPreviewRequest request, CancellationToken ct)
    {
        if (request.Items.Any(i => i is null))
        {
            return Error.Validation("Items", "Lista pozycji zawiera pusty element.");
        }

        var quantities = request.Items
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        var found = await products.FindManyAsync(quantities.Keys, ct);
        if (found.Count != quantities.Count)
        {
            return OrderErrors.ProductUnavailable;
        }

        var normalizedCodes = Order.NormalizeCodes(request.PromoCode, request.PromoCodes);
        var vouchers = normalizedCodes.Count > 0
            ? await discountCodes.FindByCodesAsync(normalizedCodes, ct)
            : [];

        var lines = found.Select(p => new OrderLine(p, quantities[p.Id])).ToList();
        var quote = Order.Quote(currentUser.Email, lines, timeProvider.GetUtcNow(), promoCode: null, normalizedCodes, vouchers);
        if (!quote.IsSuccess)
        {
            return quote.Error;
        }

        var q = quote.Value;
        return new OrderPreviewResponse(
            q.Items.Select(i => new OrderItemResponse(i.ProductId, i.ProductName, i.UnitPrice.Amount, i.Quantity, i.LineTotal.Amount)).ToList(),
            q.AppliedPromoCodes,
            q.Subtotal.Amount,
            q.PromoDiscount.Amount,
            q.Total.Amount);
    }

    public async Task<Result<PlacedOrder>> AdminPlaceAsync(
        AdminPlaceOrderRequest request, string? idempotencyKey, CancellationToken ct)
    {
        var discount = Money.Create(request.AdminDiscount ?? 0m, nameof(request.AdminDiscount));
        if (!discount.IsSuccess)
        {
            return discount.Error;
        }

        var customerEmail = string.IsNullOrWhiteSpace(request.CustomerEmail)
            ? currentUser.Email
            : request.CustomerEmail.Trim();

        return await PlaceCoreAsync(request, customerEmail, idempotencyKey, discount.Value, request.AdminDiscountReason, ct);
    }

    private async Task<Result<PlacedOrder>> PlaceCoreAsync(
        PlaceOrderRequest request,
        string customerEmail,
        string? idempotencyKey,
        Money adminDiscount,
        string? adminDiscountReason,
        CancellationToken ct)
    {
        if (request.Items.Any(i => i is null))
        {
            return Error.Validation("Items", "Lista pozycji zawiera pusty element.");
        }

        if (idempotencyKey is not null)
        {
            idempotencyKey = idempotencyKey.Trim();
            if (idempotencyKey.Length is 0 or > Order.IdempotencyKeyMaxLength)
            {
                return Error.Validation("Idempotency-Key", $"Klucz idempotencji musi mieć od 1 do {Order.IdempotencyKeyMaxLength} znaków.");
            }
        }

        var quantities = request.Items
            .GroupBy(i => i.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));
        var address = request.ShippingAddress.ToDomain();
        var normalizedCodes = Order.NormalizeCodes(request.PromoCode, request.PromoCodes);
        var normalizedPromoCode = normalizedCodes.Count > 0 ? string.Join(", ", normalizedCodes) : null;
        var normalizedReason = adminDiscount == Money.Zero || string.IsNullOrWhiteSpace(adminDiscountReason)
            ? null
            : adminDiscountReason.Trim();

        if (idempotencyKey is not null
            && await FindReplayAsync(idempotencyKey, quantities, address, normalizedPromoCode, adminDiscount, normalizedReason, ct) is { } replay)
        {
            return replay;
        }

        var found = await products.FindManyAsync(quantities.Keys, ct);
        if (found.Count != quantities.Count)
        {
            return OrderErrors.ProductUnavailable;
        }

        var vouchers = normalizedCodes.Count > 0
            ? await discountCodes.FindByCodesAsync(normalizedCodes, ct)
            : [];

        var lines = found.Select(p => new OrderLine(p, quantities[p.Id])).ToList();
        var placed = Order.Place(currentUser.UserId, customerEmail, address, lines,
            idempotencyKey, timeProvider.GetUtcNow(), promoCode: null, adminDiscount, normalizedReason,
            promoCodes: normalizedCodes, discountCodes: vouchers);
        if (!placed.IsSuccess)
        {
            return placed.Error;
        }

        orders.Add(placed.Value);
        var saved = await unitOfWork.SaveChangesAsync(ct);
        if (saved.IsSuccess)
        {
            return new PlacedOrder(OrderResponse.From(placed.Value), IsReplay: false);
        }

        // Równoległe żądanie z tym samym kluczem mogło wygrać wyścig (unikalny indeks albo konflikt stanu magazynu)
        if (idempotencyKey is not null
            && await FindReplayAsync(idempotencyKey, quantities, address, normalizedPromoCode, adminDiscount, normalizedReason, ct) is { } concurrentReplay)
        {
            return concurrentReplay;
        }

        return saved.Error;
    }

    public Task<PagedResponse<OrderSummary>> GetMineAsync(PageRequest page, CancellationToken ct) =>
        orders.SearchAsync(currentUser.UserId, null, page, ct: ct);

    public async Task<Result<OrderResponse>> GetMineAsync(OrderId id, CancellationToken ct) =>
        await orders.FindAsync(id, ct) is { } order && order.UserId == currentUser.UserId
            ? OrderResponse.From(order)
            : OrderErrors.NotFound;

    public async Task<Result<OrderResponse>> CancelMineAsync(OrderId id, CancellationToken ct)
    {
        var order = await orders.FindAsync(id, ct);
        if (order is null || order.UserId != currentUser.UserId)
        {
            return OrderErrors.NotFound;
        }

        if (order.Status != OrderStatus.New)
        {
            return Error.Conflict("order.cancel_not_allowed", "Można anulować tylko zamówienie w statusie Nowe.");
        }

        var result = order.Cancel(timeProvider.GetUtcNow());
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(ct);
        return saved.IsSuccess ? OrderResponse.From(order) : saved.Error;
    }

    public Task<PagedResponse<OrderSummary>> SearchAsync(OrderSearchRequest request, CancellationToken ct) =>
        orders.SearchAsync(null, request.Status, request, request.Search, request.Sort, ct);

    public async Task<Result<OrderResponse>> GetAsync(OrderId id, CancellationToken ct) =>
        await orders.FindAsync(id, ct) is { } order ? OrderResponse.From(order) : OrderErrors.NotFound;

    public Task<Result<OrderResponse>> MarkAsPaidAsync(OrderId id, CancellationToken ct) =>
        ExecuteAsync(id, (order, now) => order.MarkAsPaid(now), ct);

    public Task<Result<OrderResponse>> ShipAsync(OrderId id, CancellationToken ct) =>
        ExecuteAsync(id, (order, now) => order.Ship(now), ct);

    public Task<Result<OrderResponse>> MarkAsDeliveredAsync(OrderId id, CancellationToken ct) =>
        ExecuteAsync(id, (order, now) => order.MarkAsDelivered(now), ct);

    /// <summary>Towar wraca do magazynu w handlerze zdarzenia OrderCancelled, w tej samej transakcji.</summary>
    public Task<Result<OrderResponse>> CancelAsync(OrderId id, CancellationToken ct) =>
        ExecuteAsync(id, (order, now) => order.Cancel(now), ct);

    public async Task<Result<OrderResponse>> ApplyAdminDiscountAsync(
        OrderId id, ApplyAdminDiscountRequest request, CancellationToken ct)
    {
        var amount = Money.Create(request.Amount, nameof(ApplyAdminDiscountRequest.Amount));
        if (!amount.IsSuccess)
        {
            return amount.Error;
        }

        return await ExecuteAsync(id, (order, now) => order.ApplyAdminDiscount(amount.Value, request.Reason, now), ct);
    }

    private async Task<Result<OrderResponse>> ExecuteAsync(OrderId id, Func<Order, DateTimeOffset, Result> action, CancellationToken ct)
    {
        var order = await orders.FindAsync(id, ct);
        if (order is null)
        {
            return OrderErrors.NotFound;
        }

        var result = action(order, timeProvider.GetUtcNow());
        if (!result.IsSuccess)
        {
            return result.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(ct);
        return saved.IsSuccess ? OrderResponse.From(order) : saved.Error;
    }

    private async Task<Result<PlacedOrder>?> FindReplayAsync(
        string idempotencyKey,
        IReadOnlyDictionary<ProductId, int> quantities,
        ShippingAddress address,
        string? normalizedPromoCode,
        Money adminDiscount,
        string? normalizedReason,
        CancellationToken ct)
    {
        var existing = await orders.FindByIdempotencyKeyAsync(currentUser.UserId, idempotencyKey, ct);
        if (existing is null)
        {
            return null;
        }

        return existing.HasSameLines(quantities)
            && existing.ShippingAddress == address
            && existing.AppliedPromoCode == normalizedPromoCode
            && existing.AdminDiscount == adminDiscount
            && existing.AdminDiscountReason == normalizedReason
            ? new PlacedOrder(OrderResponse.From(existing), IsReplay: true)
            : (Result<PlacedOrder>)OrderErrors.IdempotencyKeyReused;
    }
}

/// <summary><see cref="IsReplay"/> = true, gdy zwrócono zamówienie złożone wcześniej z tym samym kluczem idempotencji.</summary>
public sealed record PlacedOrder(OrderResponse Order, bool IsReplay);
