using System.ComponentModel.DataAnnotations;
using ShopService.Domain;
using ShopService.Domain.Entities;

namespace ShopService.Application.Contracts;

public sealed record OrderLineRequest
{
    [Required]
    public ProductId ProductId { get; init; }

    [Range(1, Order.MaxQuantityPerLine)]
    public int Quantity { get; init; }
}

public sealed record ShippingAddressRequest
{
    [Required, MaxLength(ShippingAddress.RecipientMaxLength)]
    public string Recipient { get; init; } = string.Empty;

    [Required, MaxLength(ShippingAddress.StreetMaxLength)]
    public string Street { get; init; } = string.Empty;

    [Required, RegularExpression(@"^\d{2}-\d{3}$", ErrorMessage = "Kod pocztowy musi mieć format 00-000.")]
    public string PostalCode { get; init; } = string.Empty;

    [Required, MaxLength(ShippingAddress.CityMaxLength)]
    public string City { get; init; } = string.Empty;

    [Required, Phone, MaxLength(ShippingAddress.PhoneMaxLength)]
    public string Phone { get; init; } = string.Empty;

    public ShippingAddress ToDomain() => new(Recipient.Trim(), Street.Trim(), PostalCode.Trim(), City.Trim(), Phone.Trim());
}

/// <summary>Koszyk trzyma front-end; przy składaniu zamówienia ceny i dostępność są liczone od nowa po stronie serwera.</summary>
public record PlaceOrderRequest
{
    [Required, MinLength(1), MaxLength(Order.MaxLines)]
    public IReadOnlyList<OrderLineRequest> Items { get; init; } = [];

    [Required]
    public ShippingAddressRequest ShippingAddress { get; init; } = null!;

    [MaxLength(DiscountCode.CodeMaxLength)]
    public string? PromoCode { get; init; }

    [MaxLength(Order.MaxPromoCodesPerOrder)]
    public IReadOnlyList<string>? PromoCodes { get; init; }
}

public sealed record OrderPreviewRequest
{
    [Required, MinLength(1), MaxLength(Order.MaxLines)]
    public IReadOnlyList<OrderLineRequest> Items { get; init; } = [];

    [MaxLength(DiscountCode.CodeMaxLength)]
    public string? PromoCode { get; init; }

    [MaxLength(Order.MaxPromoCodesPerOrder)]
    public IReadOnlyList<string>? PromoCodes { get; init; }
}

public sealed record OrderPreviewResponse(
    IReadOnlyList<OrderItemResponse> Items,
    IReadOnlyList<string> AppliedPromoCodes,
    decimal Subtotal,
    decimal PromoDiscount,
    decimal Total);

public sealed record AdminPlaceOrderRequest : PlaceOrderRequest
{
    [EmailAddress, MaxLength(Order.EmailMaxLength)]
    public string? CustomerEmail { get; init; }

    [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)]
    public decimal? AdminDiscount { get; init; }

    [MaxLength(Order.AdminDiscountReasonMaxLength)]
    public string? AdminDiscountReason { get; init; }
}

public sealed record ApplyAdminDiscountRequest
{
    [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true)]
    public decimal Amount { get; init; }

    [MaxLength(Order.AdminDiscountReasonMaxLength)]
    public string? Reason { get; init; }
}

public enum OrderSort
{
    Newest,
    Oldest,
    TotalDesc,
    TotalAsc
}

public sealed record OrderSearchRequest : PageRequest
{
    public OrderStatus? Status { get; init; }

    [MaxLength(100)]
    public string? Search { get; init; }

    public OrderSort Sort { get; init; } = OrderSort.Newest;
}

public sealed record OrderSummary(
    OrderId Id,
    UserId UserId,
    string CustomerEmail,
    string Recipient,
    OrderStatus Status,
    decimal Total,
    int ItemCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record OrderItemResponse(ProductId ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record OrderResponse(
    OrderId Id,
    UserId UserId,
    string CustomerEmail,
    OrderStatus Status,
    IReadOnlyList<OrderStatus> AllowedNextStatuses,
    string? AppliedPromoCode,
    IReadOnlyList<string> AppliedPromoCodes,
    decimal Subtotal,
    decimal PromoDiscount,
    decimal AdminDiscount,
    string? AdminDiscountReason,
    decimal Total,
    ShippingAddress ShippingAddress,
    IReadOnlyList<OrderItemResponse> Items,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static OrderResponse From(Order order) => new(
        order.Id,
        order.UserId,
        order.CustomerEmail,
        order.Status,
        Enum.GetValues<OrderStatus>().Where(order.CanChangeStatusTo).ToList(),
        order.AppliedPromoCode,
        Order.NormalizeCodes(order.AppliedPromoCode, null),
        order.Subtotal.Amount,
        order.PromoDiscount.Amount,
        order.AdminDiscount.Amount,
        order.AdminDiscountReason,
        order.Total.Amount,
        order.ShippingAddress,
        order.Items.Select(i => new OrderItemResponse(i.ProductId, i.ProductName, i.UnitPrice.Amount, i.Quantity, i.LineTotal.Amount)).ToList(),
        order.CreatedAt,
        order.UpdatedAt);
}
