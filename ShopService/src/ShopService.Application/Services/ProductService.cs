using System.Text.RegularExpressions;
using ShopService.Application.Abstractions;
using ShopService.Application.Common;
using ShopService.Application.Contracts;
using ShopService.Domain;
using ShopService.Domain.Common;
using ShopService.Domain.Entities;

namespace ShopService.Application.Services;

public sealed partial class ProductService(
    IProductRepository products,
    ICategoryRepository categories,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    [GeneratedRegex(@"^(https?://\S+|/[a-zA-Z0-9._/\-]+)$")]
    private static partial Regex SafeImageUrlRegex();
    public Task<PagedResponse<ProductListItem>> SearchAsync(ProductSearchRequest request, bool includeInactive, CancellationToken ct) =>
        products.SearchAsync(request, includeInactive, ct);

    public async Task<Result<ProductResponse>> GetAsync(ProductId id, bool includeInactive, CancellationToken ct) =>
        await products.GetAsync(id, includeInactive, ct) is { } product ? product : ProductErrors.NotFound;

    public async Task<Result<ProductResponse>> CreateAsync(CreateProductRequest request, CancellationToken ct)
    {
        if (!await categories.ExistsAsync(request.CategoryId, ct))
        {
            return ProductErrors.CategoryNotFound;
        }

        var price = Money.Create(request.Price, nameof(request.Price));
        if (!price.IsSuccess)
        {
            return price.Error;
        }

        var images = ValidateImageUrls(request.ImageUrls, request.ImageUrl);
        if (!images.IsSuccess)
        {
            return images.Error;
        }

        var now = timeProvider.GetUtcNow();
        var created = Product.Create(request.CategoryId, request.Name, request.Description, price.Value, request.Stock,
            request.ImageUrl, request.IsActive, now, images.Value);
        if (!created.IsSuccess)
        {
            return created.Error;
        }

        var promoted = created.Value.SetPromotion(
            request.PromotionType, request.PromotionDiscountPercent, request.PromotionCode,
            request.PromotionStartsAt, request.PromotionEndsAt, now);
        if (!promoted.IsSuccess)
        {
            return promoted.Error;
        }

        products.Add(created.Value);
        return await SaveAndGetAsync(created.Value.Id, ct);
    }

    /// <summary>
    /// Edycja danych katalogowych. Stan magazynowy zostaje bez zmian – zamówienie złożone w trakcie edycji nie zostanie
    /// nadpisane. Gdy zamówienie trafi dokładnie między odczyt a zapis, token współbieżności zwróci konflikt (409).
    /// </summary>
    public async Task<Result<ProductResponse>> UpdateAsync(ProductId id, ProductRequest request, CancellationToken ct)
    {
        var product = await products.FindAsync(id, ct);
        if (product is null)
        {
            return ProductErrors.NotFound;
        }

        var price = Money.Create(request.Price, nameof(request.Price));
        if (!price.IsSuccess)
        {
            return price.Error;
        }

        var images = ValidateImageUrls(request.ImageUrls, request.ImageUrl);
        if (!images.IsSuccess)
        {
            return images.Error;
        }

        // Błąd walidacji zostawia encję zmienioną tylko w pamięci – bez SaveChanges nic nie trafia do bazy
        var now = timeProvider.GetUtcNow();
        var details = product.UpdateDetails(request.Name, request.Description, request.ImageUrl, now, images.Value);
        if (!details.IsSuccess)
        {
            return details.Error;
        }

        var priced = product.ChangePrice(price.Value, now);
        if (!priced.IsSuccess)
        {
            return priced.Error;
        }

        if (product.CategoryId != request.CategoryId)
        {
            if (!await categories.ExistsAsync(request.CategoryId, ct))
            {
                return ProductErrors.CategoryNotFound;
            }

            product.MoveToCategory(request.CategoryId, now);
        }

        if (request.IsActive && !product.IsActive)
        {
            product.Activate(now);
        }
        else if (!request.IsActive && product.IsActive)
        {
            product.Deactivate(now);
        }

        var promoted = product.SetPromotion(
            request.PromotionType, request.PromotionDiscountPercent, request.PromotionCode,
            request.PromotionStartsAt, request.PromotionEndsAt, now);
        if (!promoted.IsSuccess)
        {
            return promoted.Error;
        }

        return await SaveAndGetAsync(id, ct);
    }

    /// <summary>Korekta stanu o różnicę – bezpieczna przy równoległych zamówieniach, w odróżnieniu od ustawienia wartości.</summary>
    public async Task<Result<ProductResponse>> AdjustStockAsync(ProductId id, AdjustStockRequest request, CancellationToken ct)
    {
        var product = await products.FindAsync(id, ct);
        if (product is null)
        {
            return ProductErrors.NotFound;
        }

        var adjusted = product.AdjustStock(request.Delta, timeProvider.GetUtcNow());
        if (!adjusted.IsSuccess)
        {
            return adjusted.Error;
        }

        return await SaveAndGetAsync(id, ct);
    }

    public async Task<Result> DeleteAsync(ProductId id, CancellationToken ct)
    {
        var product = await products.FindAsync(id, ct);
        if (product is null)
        {
            return ProductErrors.NotFound;
        }
        if (await products.IsUsedInOrdersAsync(id, ct))
        {
            return ProductErrors.UsedInOrders;
        }

        products.Remove(product);
        return await unitOfWork.SaveChangesAsync(ct);
    }

    private static Result<IReadOnlyList<string>> ValidateImageUrls(IReadOnlyList<string>? imageUrls, string? singleImageUrl)
    {
        var source = imageUrls ?? (string.IsNullOrWhiteSpace(singleImageUrl) ? [] : [singleImageUrl]);
        var normalized = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var raw in source)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                continue;
            }

            var trimmed = raw.Trim();
            if (trimmed.Contains("..", StringComparison.Ordinal)
                || trimmed.StartsWith("//", StringComparison.Ordinal)
                || trimmed.Contains('\\')
                || !SafeImageUrlRegex().IsMatch(trimmed))
            {
                return Error.Validation(nameof(ProductRequest.ImageUrls), "Każdy adres obrazka musi zaczynać się od https://, http:// lub /.");
            }

            if (seen.Add(trimmed))
            {
                normalized.Add(trimmed);
            }
        }

        if (normalized.Count > Product.MaxImages)
        {
            return Error.Validation(nameof(ProductRequest.ImageUrls), $"Produkt może mieć najwyżej {Product.MaxImages} zdjęć.");
        }

        return normalized;
    }

    private async Task<Result<ProductResponse>> SaveAndGetAsync(ProductId id, CancellationToken ct)
    {
        var saved = await unitOfWork.SaveChangesAsync(ct);
        if (!saved.IsSuccess)
        {
            return saved.Error;
        }

        return (await products.GetAsync(id, includeInactive: true, ct))!;
    }
}
