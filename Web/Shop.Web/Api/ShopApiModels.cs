using System.ComponentModel.DataAnnotations;

namespace Shop.Web.Api;

// Kontrakty Shop API (ShopService.Application.Contracts) – kopia po stronie klienta, bez zależności od warstw serwisu.

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount, int TotalPages);

public sealed record CategoryDto(Guid Id, string Name, string Slug, string? Description, int ProductCount);

public enum ProductSort
{
    Newest,
    Name,
    PriceAsc,
    PriceDesc
}

public sealed record ProductListItemDto(
    Guid Id, string Name, decimal Price, string? ImageUrl, Guid CategoryId, string CategoryName, int Stock, bool IsActive);

public sealed record ProductDto(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    string? ImageUrl,
    bool IsActive,
    Guid CategoryId,
    string CategoryName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public enum OrderStatus
{
    New,
    Paid,
    Shipped,
    Delivered,
    Cancelled
}

public sealed record OrderSummaryDto(
    Guid Id, Guid UserId, string CustomerEmail, OrderStatus Status, decimal Total, int ItemCount,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

public sealed record ShippingAddressDto(string Recipient, string Street, string PostalCode, string City, string Phone);

public sealed record OrderItemDto(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record OrderDto(
    Guid Id,
    Guid UserId,
    string CustomerEmail,
    OrderStatus Status,
    IReadOnlyList<OrderStatus> AllowedNextStatuses,
    decimal Total,
    ShippingAddressDto ShippingAddress,
    IReadOnlyList<OrderItemDto> Items,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record ProductQuery(Guid? CategoryId, string? Search, ProductSort Sort, int Page, int PageSize);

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
    [Range(typeof(decimal), "0.01", "1000000", ErrorMessage = "Cena musi mieścić się w zakresie 0,01–1 000 000 zł.")]
    public decimal? Price { get; set; }

    /// <summary>Tylko stan początkowy nowego produktu – później stan zmienia się korektą o różnicę (<see cref="StockAdjustmentForm"/>).</summary>
    [Required(ErrorMessage = "Stan magazynowy jest wymagany.")]
    [Range(0, 1_000_000, ErrorMessage = "Stan magazynowy musi mieścić się w zakresie 0–1 000 000.")]
    public int? Stock { get; set; }

    [Url(ErrorMessage = "Podaj pełny adres obrazka (https://…).")]
    [MaxLength(500, ErrorMessage = "Adres obrazka może mieć najwyżej 500 znaków.")]
    public string? ImageUrl { get; set; }

    public bool IsActive { get; set; } = true;

    public static ProductForm From(ProductDto product) => new()
    {
        CategoryId = product.CategoryId,
        Name = product.Name,
        Description = product.Description,
        Price = product.Price,
        Stock = product.Stock,
        ImageUrl = product.ImageUrl,
        IsActive = product.IsActive
    };
}

/// <summary>Korekta stanu o różnicę: +10 po dostawie, −2 po inwentaryzacji.</summary>
public sealed class StockAdjustmentForm
{
    [Required(ErrorMessage = "Podaj liczbę sztuk.")]
    [Range(-1_000_000, 1_000_000, ErrorMessage = "Korekta musi mieścić się w zakresie ±1 000 000.")]
    public int? Delta { get; set; }
}
