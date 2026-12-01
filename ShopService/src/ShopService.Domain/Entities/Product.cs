using ShopService.Domain.Common;

namespace ShopService.Domain.Entities;

/// <summary>
/// Produkt w katalogu. Każda zmiana to osobna operacja biznesowa – w szczególności edycja danych katalogowych nie
/// dotyka stanu magazynowego, który zmieniają tylko zamówienia (<see cref="RemoveFromStock"/>, <see cref="ReturnToStock"/>)
/// i korekta o różnicę (<see cref="AdjustStock"/>). Dzięki temu zapis formularza nie nadpisze sprzedaży złożonej w międzyczasie.
/// </summary>
public class Product
{
    public const int NameMaxLength = 200;
    public const int DescriptionMaxLength = 4000;
    public const int ImageUrlMaxLength = 500;
    public const int MaxStock = 1_000_000;
    public static readonly Money MaxPrice = Money.From(1_000_000m);

    private Product()
    {
    }

    public ProductId Id { get; private set; }

    public CategoryId CategoryId { get; private set; }
    public Category Category { get; private set; } = null!;

    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public Money Price { get; private set; }
    public int Stock { get; private set; }
    public string? ImageUrl { get; private set; }
    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Token współbieżności (xmin w PostgreSQL) - chroni stan magazynu przy równoległych zamówieniach.</summary>
    public uint Version { get; private set; }

    public static Result<Product> Create(
        CategoryId categoryId, string name, string? description, Money price, int initialStock, string? imageUrl, bool isActive, DateTimeOffset now)
    {
        if (initialStock is < 0 or > MaxStock)
        {
            return Error.Validation(nameof(Stock), $"Stan magazynowy musi mieścić się w zakresie 0–{MaxStock}.");
        }

        var product = new Product
        {
            Id = ProductId.New(),
            CategoryId = categoryId,
            Stock = initialStock,
            IsActive = isActive,
            CreatedAt = now
        };

        var details = product.UpdateDetails(name, description, imageUrl, now);
        if (!details.IsSuccess)
        {
            return details.Error;
        }

        var priced = product.ChangePrice(price, now);
        return priced.IsSuccess ? product : priced.Error;
    }

    /// <summary>Nazwa, opis i obrazek – dane widoczne w katalogu.</summary>
    public Result UpdateDetails(string name, string? description, string? imageUrl, DateTimeOffset now)
    {
        name = name.Trim();
        if (name.Length is 0 or > NameMaxLength)
        {
            return Error.Validation(nameof(Name), $"Nazwa musi mieć od 1 do {NameMaxLength} znaków.");
        }

        description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (description is { Length: > DescriptionMaxLength })
        {
            return Error.Validation(nameof(Description), $"Opis może mieć najwyżej {DescriptionMaxLength} znaków.");
        }

        imageUrl = string.IsNullOrWhiteSpace(imageUrl) ? null : imageUrl.Trim();
        if (imageUrl is { Length: > ImageUrlMaxLength })
        {
            return Error.Validation(nameof(ImageUrl), $"Adres obrazka może mieć najwyżej {ImageUrlMaxLength} znaków.");
        }

        Name = name;
        Description = description;
        ImageUrl = imageUrl;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Nowa cena dotyczy tylko przyszłych zamówień – złożone mają cenę skopiowaną w chwili zakupu.</summary>
    public Result ChangePrice(Money price, DateTimeOffset now)
    {
        if (price == Money.Zero || price > MaxPrice)
        {
            return Error.Validation(nameof(Price), "Cena musi być większa od zera i nie większa niż 1 000 000 zł.");
        }

        Price = price;
        UpdatedAt = now;
        return Result.Success();
    }

    /// <summary>Istnienie kategorii sprawdza warstwa aplikacji (to inny agregat).</summary>
    public void MoveToCategory(CategoryId categoryId, DateTimeOffset now)
    {
        CategoryId = categoryId;
        UpdatedAt = now;
    }

    /// <summary>Produkt widoczny w sklepie i dostępny do zamówienia.</summary>
    public void Activate(DateTimeOffset now)
    {
        IsActive = true;
        UpdatedAt = now;
    }

    /// <summary>Produkt ukryty w sklepie; złożone zamówienia pozostają bez zmian.</summary>
    public void Deactivate(DateTimeOffset now)
    {
        IsActive = false;
        UpdatedAt = now;
    }

    /// <summary>
    /// Korekta stanu o różnicę (dostawa: +10, inwentaryzacja: −2). W odróżnieniu od ustawienia wartości bezwzględnej
    /// nie gubi zamówień złożonych od chwili otwarcia formularza.
    /// </summary>
    public Result AdjustStock(int delta, DateTimeOffset now)
    {
        if (delta == 0)
        {
            return Error.Validation("Delta", "Korekta musi być różna od zera.");
        }

        var newStock = (long)Stock + delta;
        if (newStock < 0)
        {
            return Error.Conflict("product.stock_below_zero",
                $"Stan magazynowy nie może spaść poniżej zera (obecnie: {Stock} szt.).");
        }
        if (newStock > MaxStock)
        {
            return Error.Validation("Delta", $"Stan magazynowy nie może przekroczyć {MaxStock} szt.");
        }

        Stock = (int)newStock;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result RemoveFromStock(int quantity, DateTimeOffset now)
    {
        if (quantity <= 0)
        {
            return Error.Validation("Quantity", "Ilość musi być dodatnia.");
        }
        if (quantity > Stock)
        {
            return Error.Conflict("product.insufficient_stock", $"Niewystarczająca ilość produktu „{Name}” w magazynie (dostępne: {Stock}).");
        }

        Stock -= quantity;
        UpdatedAt = now;
        return Result.Success();
    }

    public void ReturnToStock(int quantity, DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        Stock += quantity;
        UpdatedAt = now;
    }
}
