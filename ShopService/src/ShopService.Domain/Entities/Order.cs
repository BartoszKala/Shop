using ShopService.Domain.Common;
using ShopService.Domain.Events;

namespace ShopService.Domain.Entities;

public enum OrderStatus
{
    New,
    Paid,
    Shipped,
    Delivered,
    Cancelled
}

public sealed record ShippingAddress(string Recipient, string Street, string PostalCode, string City, string Phone)
{
    public const int RecipientMaxLength = 200;
    public const int StreetMaxLength = 200;
    public const int PostalCodeMaxLength = 10;
    public const int CityMaxLength = 100;
    public const int PhoneMaxLength = 20;
}

public sealed record OrderLine(Product Product, int Quantity);

public sealed record OrderQuoteLine(ProductId ProductId, string ProductName, Money UnitPrice, int Quantity, Money LineTotal);

public sealed record OrderQuote(
    IReadOnlyList<OrderQuoteLine> Items,
    IReadOnlyList<string> AppliedPromoCodes,
    Money Subtotal,
    Money PromoDiscount,
    Money Total);

public class Order : AggregateRoot
{
    public const int MaxLines = 50;
    public const int MaxQuantityPerLine = 99;
    public const int EmailMaxLength = 256;
    public const int IdempotencyKeyMaxLength = 64;
    public const int AdminDiscountReasonMaxLength = 200;
    public const int AppliedPromoCodesMaxLength = 250;
    public const int MaxPromoCodesPerOrder = 5;

    private static readonly Dictionary<OrderStatus, OrderStatus[]> AllowedTransitions = new()
    {
        [OrderStatus.New] = [OrderStatus.Paid, OrderStatus.Cancelled],
        [OrderStatus.Paid] = [OrderStatus.Shipped, OrderStatus.Cancelled],
        [OrderStatus.Shipped] = [OrderStatus.Delivered],
        [OrderStatus.Delivered] = [],
        [OrderStatus.Cancelled] = []
    };

    private readonly List<OrderItem> _items = [];

    private Order()
    {
    }

    public OrderId Id { get; private set; }

    /// <summary>Id użytkownika z IdentityService (claim <c>sub</c>).</summary>
    public UserId UserId { get; private set; }

    public string CustomerEmail { get; private set; } = string.Empty;
    public ShippingAddress ShippingAddress { get; private set; } = null!;
    public OrderStatus Status { get; private set; }
    public string? AppliedPromoCode { get; private set; }
    public Money Subtotal { get; private set; }
    public Money PromoDiscount { get; private set; }
    public Money AdminDiscount { get; private set; }
    public string? AdminDiscountReason { get; private set; }
    public Money Total { get; private set; }

    /// <summary>Klucz z nagłówka <c>Idempotency-Key</c> – ponowne wysłanie tego samego zamówienia nie tworzy drugiego.</summary>
    public string? IdempotencyKey { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public IReadOnlyList<OrderItem> Items => _items;

    /// <summary>Wycena zamówienia bez zapisu ani zmniejszania stanów magazynowych i limitów kuponów.</summary>
    public static Result<OrderQuote> Quote(
        string customerEmail,
        IReadOnlyList<OrderLine> lines,
        DateTimeOffset now,
        string? promoCode = null,
        IReadOnlyList<string>? promoCodes = null,
        IReadOnlyList<DiscountCode>? discountCodes = null)
    {
        var pricing = CalculatePricing(customerEmail, lines, now, promoCode, promoCodes, discountCodes);
        if (!pricing.IsSuccess)
        {
            return pricing.Error;
        }

        var (quoteLines, normalizedCodes, _, subtotal, promoDiscount, afterPromo) = pricing.Value;
        return new OrderQuote(quoteLines, normalizedCodes, subtotal, promoDiscount, afterPromo);
    }

    /// <summary>Tworzy zamówienie i zdejmuje towar z magazynu. Ceny i nazwy są kopiowane z produktów w chwili zakupu.</summary>
    public static Result<Order> Place(
        UserId userId,
        string customerEmail,
        ShippingAddress address,
        IReadOnlyList<OrderLine> lines,
        string? idempotencyKey,
        DateTimeOffset now,
        string? promoCode = null,
        Money? adminDiscount = null,
        string? adminDiscountReason = null,
        IReadOnlyList<string>? promoCodes = null,
        IReadOnlyList<DiscountCode>? discountCodes = null)
    {
        if (idempotencyKey is { Length: 0 or > IdempotencyKeyMaxLength })
        {
            return Error.Validation("Idempotency-Key", $"Klucz idempotencji musi mieć od 1 do {IdempotencyKeyMaxLength} znaków.");
        }

        var pricing = CalculatePricing(customerEmail, lines, now, promoCode, promoCodes, discountCodes);
        if (!pricing.IsSuccess)
        {
            return pricing.Error;
        }

        var (quoteLines, normalizedCodes, matchedVouchers, subtotal, promoDiscount, afterPromo) = pricing.Value;
        var linePrices = quoteLines.ToDictionary(l => l.ProductId, l => l.UnitPrice);

        var discount = adminDiscount ?? Money.Zero;
        if (discount > afterPromo)
        {
            return Error.Validation(nameof(AdminDiscount),
                $"Rabat nie może przekroczyć kwoty po kodach rabatowych ({afterPromo}).");
        }

        var normalizedReason = discount == Money.Zero || string.IsNullOrWhiteSpace(adminDiscountReason)
            ? null
            : adminDiscountReason.Trim();
        if (normalizedReason is { Length: > AdminDiscountReasonMaxLength })
        {
            return Error.Validation(nameof(AdminDiscountReason),
                $"Powód rabatu może mieć najwyżej {AdminDiscountReasonMaxLength} znaków.");
        }

        var appliedCodesText = normalizedCodes.Count > 0 ? string.Join(", ", normalizedCodes) : null;
        if (appliedCodesText is { Length: > AppliedPromoCodesMaxLength })
        {
            return Error.Validation("PromoCode", "Łączna długość kodów promocyjnych jest zbyt duża.");
        }

        var order = new Order
        {
            Id = OrderId.New(),
            UserId = userId,
            CustomerEmail = customerEmail.Trim(),
            ShippingAddress = address,
            Status = OrderStatus.New,
            AppliedPromoCode = appliedCodesText,
            Subtotal = subtotal,
            PromoDiscount = promoDiscount,
            AdminDiscount = discount,
            AdminDiscountReason = normalizedReason,
            Total = afterPromo - discount,
            IdempotencyKey = idempotencyKey,
            CreatedAt = now,
            UpdatedAt = now
        };

        foreach (var (product, quantity) in lines)
        {
            product.RemoveFromStock(quantity, now);
            order._items.Add(OrderItem.Create(order.Id, product, linePrices[product.Id], quantity));
        }

        foreach (var voucher in matchedVouchers)
        {
            var redeemed = voucher.Redeem(customerEmail, now);
            if (!redeemed.IsSuccess)
            {
                return redeemed.Error;
            }
        }

        order.Raise(new OrderPlaced(
            order.Id,
            order.UserId,
            order.CustomerEmail,
            order.ShippingAddress,
            order._items.Select(i => new OrderPlaced.Line(i.ProductName, i.UnitPrice, i.Quantity, i.LineTotal)).ToList(),
            order.Subtotal,
            order.PromoDiscount,
            order.AdminDiscount,
            order.AppliedPromoCode,
            order.Total,
            order._items.Sum(i => i.Quantity),
            now));
        return order;
    }

    private sealed record CalculatedPricing(
        IReadOnlyList<OrderQuoteLine> QuoteLines,
        IReadOnlyList<string> NormalizedCodes,
        IReadOnlyList<DiscountCode> MatchedVouchers,
        Money Subtotal,
        Money PromoDiscount,
        Money AfterPromo);

    private static Result<CalculatedPricing> CalculatePricing(
        string customerEmail,
        IReadOnlyList<OrderLine> lines,
        DateTimeOffset now,
        string? promoCode,
        IReadOnlyList<string>? promoCodes,
        IReadOnlyList<DiscountCode>? discountCodes)
    {
        if (lines.Count == 0)
        {
            return Error.Validation("Items", "Zamówienie musi zawierać co najmniej jeden produkt.");
        }
        if (lines.Count > MaxLines)
        {
            return Error.Validation("Items", $"Zamówienie może zawierać najwyżej {MaxLines} pozycji.");
        }
        if (lines.DistinctBy(l => l.Product.Id).Count() != lines.Count)
        {
            return Error.Validation("Items", "Każdy produkt może wystąpić w zamówieniu tylko raz.");
        }
        if (string.IsNullOrWhiteSpace(customerEmail))
        {
            return Error.Validation(nameof(CustomerEmail), "Brak adresu e-mail klienta.");
        }

        var normalizedCodes = NormalizeCodes(promoCode, promoCodes);
        if (normalizedCodes.Count > MaxPromoCodesPerOrder)
        {
            return Error.Validation("PromoCode", $"Jedno zamówienie może wykorzystać najwyżej {MaxPromoCodesPerOrder} kodów promocyjnych.");
        }

        var matchedVouchers = new List<DiscountCode>();
        foreach (var code in normalizedCodes)
        {
            if (code.Length > DiscountCode.CodeMaxLength)
            {
                return Error.Validation("PromoCode", $"Kod promocyjny może mieć najwyżej {DiscountCode.CodeMaxLength} znaków.");
            }

            var voucher = discountCodes?.FirstOrDefault(d => string.Equals(d.Code, code, StringComparison.OrdinalIgnoreCase));
            var matchesProduct = lines.Any(l => l.Product.MatchesPromoCode(code, now));

            if (voucher is null && !matchesProduct)
            {
                return Error.Validation("PromoCode",
                    $"Kod promocyjny „{code}” jest nieprawidłowy, nieaktywny lub nie dotyczy wybranych produktów.");
            }

            if (voucher is not null)
            {
                var check = voucher.CanRedeem(customerEmail, now);
                if (!check.IsSuccess)
                {
                    return check.Error;
                }

                matchedVouchers.Add(voucher);
            }
        }

        foreach (var (product, quantity) in lines)
        {
            if (quantity is < 1 or > MaxQuantityPerLine)
            {
                return Error.Validation("Quantity", $"Ilość musi mieścić się w zakresie 1–{MaxQuantityPerLine}.");
            }
            if (!product.IsActive)
            {
                return Error.Conflict("order.product_unavailable", $"Produkt „{product.Name}” nie jest już dostępny.");
            }
            if (quantity > product.Stock)
            {
                return Error.Conflict("order.insufficient_stock",
                    $"Niewystarczająca ilość produktu „{product.Name}” w magazynie (dostępne: {product.Stock}).");
            }
        }

        var quoteLines = new List<OrderQuoteLine>(lines.Count);
        foreach (var (product, quantity) in lines)
        {
            Money unitPrice;
            if (product.IsTimeLimitedPromotionActive(now))
            {
                unitPrice = product.GetEffectivePrice(now);
            }
            else
            {
                var matchedProductCode = normalizedCodes.FirstOrDefault(c => product.MatchesPromoCode(c, now));
                unitPrice = product.GetEffectivePrice(now, matchedProductCode);
            }

            quoteLines.Add(new OrderQuoteLine(product.Id, product.Name, unitPrice, quantity, unitPrice * quantity));
        }

        var subtotal = quoteLines.Select(l => l.LineTotal).Sum();
        var promoDiscount = Money.Zero;
        foreach (var voucher in matchedVouchers)
        {
            var remaining = subtotal - promoDiscount;
            promoDiscount += voucher.CalculateDiscount(remaining);
        }

        var afterPromo = subtotal - promoDiscount;
        return new CalculatedPricing(quoteLines, normalizedCodes, matchedVouchers, subtotal, promoDiscount, afterPromo);
    }

    public static IReadOnlyList<string> NormalizeCodes(string? singleCode, IReadOnlyList<string>? codes)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddTokens(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return;
            }

            foreach (var part in raw.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var upper = part.ToUpperInvariant();
                if (seen.Add(upper))
                {
                    result.Add(upper);
                }
            }
        }

        AddTokens(singleCode);
        if (codes is not null)
        {
            foreach (var code in codes)
            {
                AddTokens(code);
            }
        }

        return result;
    }

    public Result ApplyAdminDiscount(Money discount, string? reason, DateTimeOffset now)
    {
        if (Status != OrderStatus.New)
        {
            return Error.Conflict("order.discount_not_allowed", "Rabat uznaniowy można zmienić tylko dla zamówienia w statusie Nowe.");
        }

        var afterPromo = Subtotal - PromoDiscount;
        if (discount > afterPromo)
        {
            return Error.Validation(nameof(AdminDiscount),
                $"Rabat nie może przekroczyć kwoty po kodach rabatowych ({afterPromo}).");
        }

        var normalizedReason = discount == Money.Zero || string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (normalizedReason is { Length: > AdminDiscountReasonMaxLength })
        {
            return Error.Validation(nameof(AdminDiscountReason),
                $"Powód rabatu może mieć najwyżej {AdminDiscountReasonMaxLength} znaków.");
        }

        AdminDiscount = discount;
        AdminDiscountReason = normalizedReason;
        Total = afterPromo - discount;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Czy zamówienie z tym samym kluczem idempotencji ma te same pozycje (inaczej klucz użyto ponownie do innego koszyka).</summary>
    public bool HasSameLines(IReadOnlyDictionary<ProductId, int> quantities) =>
        _items.Count == quantities.Count
        && _items.All(i => quantities.TryGetValue(i.ProductId, out var quantity) && quantity == i.Quantity);

    public bool CanChangeStatusTo(OrderStatus status) => AllowedTransitions[Status].Contains(status);

    public Result MarkAsPaid(DateTimeOffset now) => TransitionTo(OrderStatus.Paid, now);

    public Result Ship(DateTimeOffset now) => TransitionTo(OrderStatus.Shipped, now);

    public Result MarkAsDelivered(DateTimeOffset now) => TransitionTo(OrderStatus.Delivered, now);

    /// <summary>Anulowanie zwraca towar do magazynu (handler zdarzenia <see cref="OrderCancelled"/>).</summary>
    public Result Cancel(DateTimeOffset now)
    {
        var result = TransitionTo(OrderStatus.Cancelled, now);
        if (result.IsSuccess)
        {
            Raise(new OrderCancelled(Id, _items.Select(i => new OrderCancelled.Line(i.ProductId, i.Quantity)).ToList(), now));
        }

        return result;
    }

    private Result TransitionTo(OrderStatus status, DateTimeOffset now)
    {
        if (!CanChangeStatusTo(status))
        {
            return Error.Conflict("order.invalid_status_transition", $"Nie można zmienić statusu zamówienia z {Status} na {status}.");
        }

        var previous = Status;
        Status = status;
        UpdatedAt = now;
        Raise(new OrderStatusChanged(Id, UserId, CustomerEmail, previous, status, Total, now));
        return Result.Success();
    }
}

public class OrderItem
{
    private OrderItem()
    {
    }

    public OrderItemId Id { get; private set; }
    public OrderId OrderId { get; private set; }

    public ProductId ProductId { get; private set; }
    public string ProductName { get; private set; } = string.Empty;
    public Money UnitPrice { get; private set; }
    public int Quantity { get; private set; }

    public Money LineTotal => UnitPrice * Quantity;

    internal static OrderItem Create(OrderId orderId, Product product, Money unitPrice, int quantity) => new()
    {
        Id = OrderItemId.New(),
        OrderId = orderId,
        ProductId = product.Id,
        ProductName = product.Name,
        UnitPrice = unitPrice,
        Quantity = quantity
    };
}
