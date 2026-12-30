using System.ComponentModel.DataAnnotations;

namespace Shop.Web.Api;

// Kontrakty Shop API dla klienta sklepu.

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);

public sealed record CategoryDto(Guid Id, string Name, string Slug, string? Description, int ProductCount);

public enum ProductSort
{
    Newest,
    Name,
    PriceAsc,
    PriceDesc,
    StockAsc,
    StockDesc
}

public enum StockFilter
{
    All,
    InStock,
    Low,
    OutOfStock
}

public enum PromotionType
{
    None,
    TimeLimited,
    PromoCode
}

public sealed record ProductListItemDto(
    Guid Id,
    string Name,
    decimal Price,
    decimal EffectivePrice,
    PromotionType PromotionType,
    int? PromotionDiscountPercent,
    string? PromotionCode,
    DateTimeOffset? PromotionStartsAt,
    DateTimeOffset? PromotionEndsAt,
    string? ImageUrl,
    Guid CategoryId,
    string CategoryName,
    int Stock,
    bool IsActive);

public sealed record ProductDto(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    decimal EffectivePrice,
    PromotionType PromotionType,
    int? PromotionDiscountPercent,
    string? PromotionCode,
    DateTimeOffset? PromotionStartsAt,
    DateTimeOffset? PromotionEndsAt,
    int Stock,
    string? ImageUrl,
    bool IsActive,
    Guid CategoryId,
    string CategoryName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string>? ImageUrls = null)
{
    public IReadOnlyList<string> GalleryImages =>
        ImageUrls is { Count: > 0 }
            ? ImageUrls.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct(StringComparer.Ordinal).ToList()
            : string.IsNullOrWhiteSpace(ImageUrl)
                ? []
                : [ImageUrl.Trim()];
}

public enum OrderStatus
{
    New,
    Paid,
    Shipped,
    Delivered,
    Cancelled
}

public sealed record OrderSummaryDto(
    Guid Id, Guid UserId, string CustomerEmail, string Recipient, OrderStatus Status, decimal Total, int ItemCount,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record ShippingAddressDto(string Recipient, string Street, string PostalCode, string City, string Phone);

public sealed record OrderItemDto(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record OrderDto(
    Guid Id,
    Guid UserId,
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
    ShippingAddressDto ShippingAddress,
    IReadOnlyList<OrderItemDto> Items,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record PublicProductQuery(
    Guid? CategoryId = null,
    string? Search = null,
    ProductSort Sort = ProductSort.Newest,
    int Page = 1,
    int PageSize = 12,
    StockFilter Stock = StockFilter.All,
    bool? HasPromotion = null);

public sealed record CartOrderLine(Guid ProductId, int Quantity);

public sealed record OrderPreviewDto(
    IReadOnlyList<OrderItemDto> Items,
    IReadOnlyList<string> AppliedPromoCodes,
    decimal Subtotal,
    decimal PromoDiscount,
    decimal Total);

public sealed class CustomerCheckoutForm
{
    [Required(ErrorMessage = "Odbiorca jest wymagany.")]
    [MaxLength(200, ErrorMessage = "Odbiorca może mieć najwyżej 200 znaków.")]
    public string Recipient { get; set; } = string.Empty;

    [Required(ErrorMessage = "Ulica i numer są wymagane.")]
    [MaxLength(200, ErrorMessage = "Ulica może mieć najwyżej 200 znaków.")]
    public string Street { get; set; } = string.Empty;

    [Required(ErrorMessage = "Kod pocztowy jest wymagany.")]
    [RegularExpression(@"^\d{2}-\d{3}$", ErrorMessage = "Kod pocztowy musi mieć format 00-000.")]
    public string PostalCode { get; set; } = string.Empty;

    [Required(ErrorMessage = "Miasto jest wymagane.")]
    [MaxLength(100, ErrorMessage = "Miasto może mieć najwyżej 100 znaków.")]
    public string City { get; set; } = string.Empty;

    [Required(ErrorMessage = "Telefon jest wymagany.")]
    [Phone(ErrorMessage = "Podaj prawidłowy numer telefonu.")]
    [MaxLength(20, ErrorMessage = "Telefon może mieć najwyżej 20 znaków.")]
    public string Phone { get; set; } = string.Empty;

    public static CustomerCheckoutForm From(ShippingAddressDto address) => new()
    {
        Recipient = address.Recipient,
        Street = address.Street,
        PostalCode = address.PostalCode,
        City = address.City,
        Phone = address.Phone
    };
}
