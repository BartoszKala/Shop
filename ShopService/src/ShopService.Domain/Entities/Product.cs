using ShopService.Domain.Common;

namespace ShopService.Domain.Entities;

public enum PromotionType
{
    None,
    TimeLimited,
    PromoCode
}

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
    public const int MaxImages = 10;
    public const int PromoCodeMaxLength = 50;
    public const int MinDiscountPercent = 1;
    public const int MaxDiscountPercent = 99;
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
    public IReadOnlyList<string> ImageUrls { get; private set; } = [];
    public bool IsActive { get; private set; }
    public PromotionType PromotionType { get; private set; } = PromotionType.None;
    public int? PromotionDiscountPercent { get; private set; }
    public string? PromotionCode { get; private set; }
    public DateTimeOffset? PromotionStartsAt { get; private set; }
    public DateTimeOffset? PromotionEndsAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Token współbieżności (xmin w PostgreSQL) - chroni stan magazynu przy równoległych zamówieniach.</summary>
    public uint Version { get; private set; }

    public static Result<Product> Create(
        CategoryId categoryId, string name, string? description, Money price, int initialStock, string? imageUrl, bool isActive, DateTimeOffset now,
        IReadOnlyList<string>? imageUrls = null)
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

        var details = product.UpdateDetails(name, description, imageUrl, now, imageUrls);
        if (!details.IsSuccess)
        {
            return details.Error;
        }

        var priced = product.ChangePrice(price, now);
        return priced.IsSuccess ? product : priced.Error;
    }

    /// <summary>Nazwa, opis i obrazki – dane widoczne w katalogu.</summary>
    public Result UpdateDetails(string name, string? description, string? imageUrl, DateTimeOffset now, IReadOnlyList<string>? imageUrls = null)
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

        List<string> normalizedImages = [];
        if (imageUrls is not null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var raw in imageUrls)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                var trimmed = raw.Trim();
                if (trimmed.Length > ImageUrlMaxLength)
                {
                    return Error.Validation(nameof(ImageUrls), $"Każdy adres obrazka może mieć najwyżej {ImageUrlMaxLength} znaków.");
                }

                if (seen.Add(trimmed))
                {
                    normalizedImages.Add(trimmed);
                }
            }
        }
        else if (!string.IsNullOrWhiteSpace(imageUrl))
        {
            var trimmed = imageUrl.Trim();
            if (trimmed.Length > ImageUrlMaxLength)
            {
                return Error.Validation(nameof(ImageUrl), $"Adres obrazka może mieć najwyżej {ImageUrlMaxLength} znaków.");
            }

            normalizedImages.Add(trimmed);
        }

        if (normalizedImages.Count > MaxImages)
        {
            return Error.Validation(nameof(ImageUrls), $"Produkt może mieć najwyżej {MaxImages} zdjęć.");
        }

        Name = name;
        Description = description;
        ImageUrls = normalizedImages;
        ImageUrl = normalizedImages.Count > 0 ? normalizedImages[0] : null;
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

    public Result SetPromotion(
        PromotionType type,
        int? discountPercent,
        string? promoCode,
        DateTimeOffset? startsAt,
        DateTimeOffset? endsAt,
        DateTimeOffset now)
    {
        if (type == PromotionType.None)
        {
            PromotionType = PromotionType.None;
            PromotionDiscountPercent = null;
            PromotionCode = null;
            PromotionStartsAt = null;
            PromotionEndsAt = null;
            UpdatedAt = now;
            return Result.Success();
        }

        if (discountPercent is not (>= MinDiscountPercent and <= MaxDiscountPercent))
        {
            return Error.Validation(nameof(PromotionDiscountPercent),
                $"Rabat musi mieścić się w zakresie {MinDiscountPercent}–{MaxDiscountPercent}%.");
        }

        startsAt = startsAt?.ToUniversalTime();
        endsAt = endsAt?.ToUniversalTime();

        if (startsAt.HasValue && endsAt.HasValue && endsAt.Value <= startsAt.Value)
        {
            return Error.Validation(nameof(PromotionEndsAt), "Data zakończenia promocji musi być późniejsza niż data rozpoczęcia.");
        }

        string? normalizedCode = null;
        if (type == PromotionType.TimeLimited)
        {
            if (!startsAt.HasValue || !endsAt.HasValue)
            {
                return Error.Validation(nameof(PromotionEndsAt), "Promocja czasowa wymaga podania daty rozpoczęcia i zakończenia.");
            }
        }
        else if (type == PromotionType.PromoCode)
        {
            normalizedCode = string.IsNullOrWhiteSpace(promoCode) ? null : promoCode.Trim().ToUpperInvariant();
            if (normalizedCode is null || normalizedCode.Length is < 3 or > PromoCodeMaxLength
                || !normalizedCode.All(IsValidPromoCodeChar))
            {
                return Error.Validation(nameof(PromotionCode),
                    $"Kod promocyjny musi mieć od 3 do {PromoCodeMaxLength} znaków (litery A–Z, cyfry, '-' lub '_').");
            }
        }
        else
        {
            return Error.Validation(nameof(PromotionType), "Nieprawidłowy rodzaj promocji.");
        }

        PromotionType = type;
        PromotionDiscountPercent = discountPercent;
        PromotionCode = normalizedCode;
        PromotionStartsAt = startsAt;
        PromotionEndsAt = endsAt;
        UpdatedAt = now;
        return Result.Success();
    }

    public bool IsTimeLimitedPromotionActive(DateTimeOffset now) =>
        PromotionType == PromotionType.TimeLimited
        && PromotionDiscountPercent is >= MinDiscountPercent and <= MaxDiscountPercent
        && PromotionStartsAt.HasValue
        && PromotionEndsAt.HasValue
        && now >= PromotionStartsAt.Value
        && now <= PromotionEndsAt.Value;

    public bool MatchesPromoCode(string? code, DateTimeOffset now)
    {
        if (PromotionType != PromotionType.PromoCode
            || PromotionDiscountPercent is not (>= MinDiscountPercent and <= MaxDiscountPercent)
            || string.IsNullOrWhiteSpace(PromotionCode)
            || string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        if (!string.Equals(PromotionCode, code.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (PromotionStartsAt.HasValue && now < PromotionStartsAt.Value)
        {
            return false;
        }
        if (PromotionEndsAt.HasValue && now > PromotionEndsAt.Value)
        {
            return false;
        }

        return true;
    }

    public Money GetEffectivePrice(DateTimeOffset now, string? promoCode = null)
    {
        if (IsTimeLimitedPromotionActive(now))
        {
            return Price.ApplyDiscountPercent(PromotionDiscountPercent!.Value);
        }
        if (MatchesPromoCode(promoCode, now))
        {
            return Price.ApplyDiscountPercent(PromotionDiscountPercent!.Value);
        }

        return Price;
    }

    private static bool IsValidPromoCodeChar(char c) =>
        c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_';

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
