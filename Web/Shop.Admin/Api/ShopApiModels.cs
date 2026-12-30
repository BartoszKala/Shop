using System.ComponentModel.DataAnnotations;

namespace Shop.Admin.Api;

// Kontrakty Shop API (ShopService.Application.Contracts) – kopia po stronie klienta, bez zależności od warstw serwisu.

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

public enum OrderSort
{
    Newest,
    Oldest,
    TotalDesc,
    TotalAsc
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
    IReadOnlyList<string>? ImageUrls = null);

public sealed record UploadedMediaDto(string Url);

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

public enum DiscountValueType
{
    Percentage,
    FixedAmount
}

public sealed record DiscountCodeDto(
    Guid Id,
    string Code,
    DiscountValueType DiscountType,
    decimal DiscountValue,
    int? MaxUses,
    int UsedCount,
    string? AssignedEmail,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool IsActive,
    string? Note,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record LowStockProductDto(Guid Id, string Name, string CategoryName, int Stock);

public sealed record DailySalesPointDto(DateOnly Date, decimal Revenue, int OrderCount);

public sealed record CategoryStatDto(Guid Id, string Name, int ProductCount, int LowStockCount, decimal Revenue);

public sealed record AdminDashboardDto(
    decimal TotalRevenue,
    int TotalOrders,
    int NewOrdersCount,
    int PaidOrdersCount,
    int ShippedOrdersCount,
    int DeliveredOrdersCount,
    int CancelledOrdersCount,
    int TotalProducts,
    int ActiveProducts,
    int TotalCategories,
    int ActiveDiscountCodesCount,
    IReadOnlyList<LowStockProductDto> LowStockProducts,
    IReadOnlyList<DailySalesPointDto> DailySales,
    IReadOnlyList<CategoryStatDto> CategoryStats,
    IReadOnlyList<OrderSummaryDto> LatestOrders);

public sealed record TrendPeriodDto(int Year, int Month, string Label);

public sealed record TrendPointDto(int Year, int Month, int UnitsSold, decimal Revenue, int OrderCount, int TrendIndex);

public sealed record ProductTrendSeriesDto(
    Guid ProductId,
    string ProductName,
    Guid CategoryId,
    string CategoryName,
    int CurrentStock,
    int TotalUnits,
    decimal TotalRevenue,
    int PeakMonth,
    string PeakMonthLabel,
    int PeakUnits,
    int? SuggestedOrderMonth,
    string SuggestedOrderTiming,
    bool OrderSoon,
    int SuggestedRestockQty,
    string SeasonalityLabel,
    IReadOnlyList<TrendPointDto> Points);

public sealed record ProductSeasonalityRowDto(
    Guid ProductId,
    string ProductName,
    Guid CategoryId,
    string CategoryName,
    int CurrentStock,
    int TotalUnits,
    decimal TotalRevenue,
    int PeakMonth,
    string PeakMonthLabel,
    int PeakUnits,
    int? SuggestedOrderMonth,
    string SuggestedOrderTiming,
    bool OrderSoon,
    int SuggestedRestockQty,
    string SeasonalityLabel,
    IReadOnlyList<int> MonthlyIndices,
    IReadOnlyList<int> MonthlyUnits);

public sealed record ProductOptionDto(
    Guid Id,
    string Name,
    Guid CategoryId,
    string CategoryName,
    int CurrentStock);

public sealed record ProductTrendsDto(
    string Mode,
    int? Year,
    int LeadTimeDays,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<TrendPeriodDto> Periods,
    IReadOnlyList<ProductOptionDto> AllProducts,
    IReadOnlyList<ProductTrendSeriesDto> SelectedSeries,
    IReadOnlyList<ProductSeasonalityRowDto> SeasonalityMatrix);

public sealed record ProductQuery(
    Guid? CategoryId,
    string? Search,
    ProductSort Sort,
    int Page,
    int PageSize,
    bool? IsActive = null,
    StockFilter Stock = StockFilter.All,
    bool? HasPromotion = null);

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

/// <summary>Formularz kategorii – te same ograniczenia co w Shop API, żeby błędy pokazać przed wysłaniem.</summary>
public sealed class CategoryForm
{
    [Required(ErrorMessage = "Nazwa jest wymagana.")]
    [MaxLength(100, ErrorMessage = "Nazwa może mieć najwyżej 100 znaków.")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(100, ErrorMessage = "Adres może mieć najwyżej 100 znaków.")]
    [RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$", ErrorMessage = "Adres może zawierać tylko małe litery, cyfry i pojedyncze myślniki.")]
    public string? Slug { get; set; }

    [MaxLength(1000, ErrorMessage = "Opis może mieć najwyżej 1000 znaków.")]
    public string? Description { get; set; }

    public static CategoryForm From(CategoryDto category) => new()
    {
        Name = category.Name,
        Slug = category.Slug,
        Description = category.Description
    };
}

public sealed class ProductForm
{
    [Required(ErrorMessage = "Wybierz kategorię.")]
    public Guid? CategoryId { get; set; }

    [Required(ErrorMessage = "Nazwa jest wymagana.")]
    [MaxLength(200, ErrorMessage = "Nazwa może mieć najwyżej 200 znaków.")]
    public string Name { get; set; } = string.Empty;

    [MaxLength(4000, ErrorMessage = "Opis może mieć najwyżej 4000 znaków.")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Cena jest wymagana.")]
    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true, ErrorMessage = "Cena musi mieścić się w zakresie 0,01–1 000 000 zł.")]
    public decimal? Price { get; set; }

    /// <summary>Tylko stan początkowy nowego produktu – później stan zmienia się korektą o różnicę (<see cref="StockAdjustmentForm"/>).</summary>
    [Required(ErrorMessage = "Stan magazynowy jest wymagany.")]
    [Range(0, 1_000_000, ErrorMessage = "Stan magazynowy musi mieścić się w zakresie 0–1 000 000.")]
    public int? Stock { get; set; }

    [RegularExpression(@"^(https?://\S+|/[a-zA-Z0-9._/\-]+)$", ErrorMessage = "Podaj adres obrazka (https://… lub /images/…).")]
    [MaxLength(500, ErrorMessage = "Adres obrazka może mieć najwyżej 500 znaków.")]
    public string? ImageUrl { get; set; }

    public List<string> ImageUrls { get; set; } = [];

    public bool IsActive { get; set; } = true;

    public PromotionType PromotionType { get; set; } = PromotionType.None;

    [Range(1, 99, ErrorMessage = "Rabat musi mieścić się w zakresie 1–99%.")]
    public int? PromotionDiscountPercent { get; set; }

    [MaxLength(50, ErrorMessage = "Kod promocyjny może mieć najwyżej 50 znaków.")]
    public string? PromotionCode { get; set; }

    public DateTime? PromotionStartsAt { get; set; }

    public DateTime? PromotionEndsAt { get; set; }

    public static ProductForm From(ProductDto product)
    {
        var images = product.ImageUrls is { Count: > 0 }
            ? product.ImageUrls.Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()).Distinct(StringComparer.Ordinal).ToList()
            : string.IsNullOrWhiteSpace(product.ImageUrl)
                ? []
                : [product.ImageUrl.Trim()];

        return new()
        {
            CategoryId = product.CategoryId,
            Name = product.Name,
            Description = product.Description,
            Price = product.Price,
            Stock = product.Stock,
            ImageUrl = images.FirstOrDefault(),
            ImageUrls = images,
            IsActive = product.IsActive,
            PromotionType = product.PromotionType,
            PromotionDiscountPercent = product.PromotionDiscountPercent,
            PromotionCode = product.PromotionCode,
            PromotionStartsAt = ToLocalInput(product.PromotionStartsAt),
            PromotionEndsAt = ToLocalInput(product.PromotionEndsAt)
        };
    }

    private static DateTime? ToLocalInput(DateTimeOffset? value)
    {
        if (value is not { } dto)
        {
            return null;
        }

        var local = dto.ToLocalTime().DateTime;
        return new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0);
    }
}

/// <summary>Korekta stanu o różnicę: +10 po dostawie, −2 po inwentaryzacji.</summary>
public sealed class StockAdjustmentForm
{
    [Required(ErrorMessage = "Podaj liczbę sztuk.")]
    [Range(-1_000_000, 1_000_000, ErrorMessage = "Korekta musi mieścić się w zakresie ±1 000 000.")]
    public int? Delta { get; set; }
}

public sealed class OrderLineForm
{
    public Guid? ProductId { get; set; }
    public int Quantity { get; set; } = 1;
}

public sealed class CreateOrderForm
{
    public List<OrderLineForm> Items { get; } = [new()];

    [EmailAddress(ErrorMessage = "Nieprawidłowy adres e-mail klienta.")]
    [MaxLength(256, ErrorMessage = "Adres e-mail może mieć najwyżej 256 znaków.")]
    public string? CustomerEmail { get; set; }

    [MaxLength(50, ErrorMessage = "Kod promocyjny może mieć najwyżej 50 znaków.")]
    public string? PromoCode { get; set; }

    public List<string> PromoCodes { get; } = [];

    [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true, ErrorMessage = "Rabat musi mieścić się w zakresie 0–1 000 000 zł.")]
    public decimal? AdminDiscount { get; set; }

    [MaxLength(200, ErrorMessage = "Powód rabatu może mieć najwyżej 200 znaków.")]
    public string? AdminDiscountReason { get; set; }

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
}

public sealed class AdminDiscountForm
{
    [Required(ErrorMessage = "Podaj kwotę rabatu (0 aby usunąć).")]
    [Range(typeof(decimal), "0", "1000000", ParseLimitsInInvariantCulture = true, ErrorMessage = "Rabat musi mieścić się w zakresie 0–1 000 000 zł.")]
    public decimal? Amount { get; set; }

    [MaxLength(200, ErrorMessage = "Powód rabatu może mieć najwyżej 200 znaków.")]
    public string? Reason { get; set; }
}

public sealed class DiscountCodeForm
{
    [MaxLength(50, ErrorMessage = "Kod rabatowy może mieć najwyżej 50 znaków.")]
    public string? Code { get; set; }

    public DiscountValueType DiscountType { get; set; } = DiscountValueType.Percentage;

    [Required(ErrorMessage = "Wartość rabatu jest wymagana.")]
    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true, ErrorMessage = "Wartość musi mieścić się w zakresie 0,01–1 000 000.")]
    public decimal? DiscountValue { get; set; } = 10m;

    [Range(1, 1_000_000, ErrorMessage = "Limit użyć musi wynosić co najmniej 1.")]
    public int? MaxUses { get; set; }

    [EmailAddress(ErrorMessage = "Nieprawidłowy adres e-mail.")]
    [MaxLength(256, ErrorMessage = "Adres e-mail może mieć najwyżej 256 znaków.")]
    public string? AssignedEmail { get; set; }

    public DateTime? StartsAt { get; set; }

    public DateTime? EndsAt { get; set; }

    public bool IsActive { get; set; } = true;

    [MaxLength(200, ErrorMessage = "Notatka może mieć najwyżej 200 znaków.")]
    public string? Note { get; set; }

    public static DiscountCodeForm From(DiscountCodeDto dto) => new()
    {
        Code = dto.Code,
        DiscountType = dto.DiscountType,
        DiscountValue = dto.DiscountValue,
        MaxUses = dto.MaxUses,
        AssignedEmail = dto.AssignedEmail,
        StartsAt = ToLocalInput(dto.StartsAt),
        EndsAt = ToLocalInput(dto.EndsAt),
        IsActive = dto.IsActive,
        Note = dto.Note
    };

    private static DateTime? ToLocalInput(DateTimeOffset? value)
    {
        if (value is not { } dto)
        {
            return null;
        }

        var local = dto.ToLocalTime().DateTime;
        return new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0);
    }
}
