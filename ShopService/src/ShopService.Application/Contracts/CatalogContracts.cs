using System.ComponentModel.DataAnnotations;
using ShopService.Domain;
using ShopService.Domain.Entities;

namespace ShopService.Application.Contracts;

public sealed record CategoryResponse(CategoryId Id, string Name, string Slug, string? Description, int ProductCount);

public sealed record CategoryRequest
{
    [Required, MaxLength(Category.NameMaxLength)]
    public string Name { get; init; } = string.Empty;

    /// <summary>Opcjonalny – gdy pusty, powstaje z nazwy (np. „Dom i ogród” → <c>dom-i-ogrod</c>).</summary>
    [MaxLength(Domain.Common.Slug.MaxLength), RegularExpression("^[a-z0-9]+(-[a-z0-9]+)*$", ErrorMessage = "Adres może zawierać tylko małe litery, cyfry i myślniki.")]
    public string? Slug { get; init; }

    [MaxLength(Category.DescriptionMaxLength)]
    public string? Description { get; init; }
}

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

public sealed record ProductSearchRequest : PageRequest
{
    public CategoryId? CategoryId { get; init; }

    [MaxLength(100)]
    public string? Search { get; init; }

    public ProductSort Sort { get; init; } = ProductSort.Newest;

    public bool? IsActive { get; init; }

    public StockFilter Stock { get; init; } = StockFilter.All;

    public bool? HasPromotion { get; init; }
}

public sealed record ProductListItem(
    ProductId Id,
    string Name,
    decimal Price,
    decimal EffectivePrice,
    PromotionType PromotionType,
    int? PromotionDiscountPercent,
    string? PromotionCode,
    DateTimeOffset? PromotionStartsAt,
    DateTimeOffset? PromotionEndsAt,
    string? ImageUrl,
    CategoryId CategoryId,
    string CategoryName,
    int Stock,
    bool IsActive);

public sealed record ProductResponse(
    ProductId Id,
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
    IReadOnlyList<string> ImageUrls,
    bool IsActive,
    CategoryId CategoryId,
    string CategoryName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

/// <summary>
/// Edycja produktu – bez stanu magazynowego. Stan zmieniają tylko zamówienia i korekta o różnicę
/// (<see cref="AdjustStockRequest"/>), więc zapis formularza nie nadpisze sprzedaży z czasu edycji.
/// </summary>
public record ProductRequest
{
    [Required]
    public CategoryId CategoryId { get; init; }

    [Required, MaxLength(Product.NameMaxLength)]
    public string Name { get; init; } = string.Empty;

    [MaxLength(Product.DescriptionMaxLength)]
    public string? Description { get; init; }

    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true)]
    public decimal Price { get; init; }

    [RegularExpression(@"^(https?://\S+|/[a-zA-Z0-9._/\-]+)$", ErrorMessage = "Podaj adres obrazka (https://… lub /images/…).")]
    [MaxLength(Product.ImageUrlMaxLength)]
    public string? ImageUrl { get; init; }

    public IReadOnlyList<string>? ImageUrls { get; init; }

    public bool IsActive { get; init; } = true;

    public PromotionType PromotionType { get; init; } = PromotionType.None;

    [Range(Product.MinDiscountPercent, Product.MaxDiscountPercent)]
    public int? PromotionDiscountPercent { get; init; }

    [MaxLength(Product.PromoCodeMaxLength)]
    public string? PromotionCode { get; init; }

    public DateTimeOffset? PromotionStartsAt { get; init; }

    public DateTimeOffset? PromotionEndsAt { get; init; }
}

/// <summary>Nowy produkt – jak edycja, plus stan początkowy.</summary>
public sealed record CreateProductRequest : ProductRequest
{
    [Range(0, Product.MaxStock)]
    public int Stock { get; init; }
}

/// <summary>Korekta stanu o różnicę: dodatnia (dostawa, zwrot) lub ujemna (inwentaryzacja, uszkodzenie).</summary>
public sealed record AdjustStockRequest
{
    [Range(-Product.MaxStock, Product.MaxStock)]
    public int Delta { get; init; }
}
