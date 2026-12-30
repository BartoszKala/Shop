using System.Net;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Memory;

namespace Shop.Web.Api;

/// <summary>Publiczny klient katalogu Shop API – wywołania bez tokenu użytkownika.</summary>
public sealed class CatalogApiClient(HttpClient http, IMemoryCache cache, ILogger<CatalogApiClient> logger)
{
    private const string CategoriesCacheKey = "catalog.categories";
    private static readonly TimeSpan CategoriesCacheDuration = TimeSpan.FromMinutes(2);

    public async Task<ApiResult<IReadOnlyList<CategoryDto>>> GetCategoriesAsync(CancellationToken ct = default)
    {
        if (cache.TryGetValue(CategoriesCacheKey, out IReadOnlyList<CategoryDto>? cached) && cached is not null)
        {
            return ApiResult<IReadOnlyList<CategoryDto>>.Success(cached);
        }

        var result = await SendGetAsync<IReadOnlyList<CategoryDto>>("api/categories", ct);
        if (result.IsSuccess)
        {
            cache.Set(CategoriesCacheKey, result.Value, CategoriesCacheDuration);
        }

        return result;
    }

    public async Task<ApiResult<CategoryDto>> GetCategoryBySlugAsync(string slug, CancellationToken ct = default)
    {
        var categories = await GetCategoriesAsync(ct);
        if (!categories.IsSuccess)
        {
            return categories.Error;
        }

        var match = categories.Value.FirstOrDefault(c => string.Equals(c.Slug, slug, StringComparison.OrdinalIgnoreCase));
        return match is not null
            ? match
            : new ApiError(StatusCodes.Status404NotFound, "category.not_found", "Kategoria nie istnieje.", new Dictionary<string, string[]>());
    }

    public Task<ApiResult<PagedResponse<ProductListItemDto>>> SearchProductsAsync(PublicProductQuery query, CancellationToken ct = default)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["categoryId"] = query.CategoryId?.ToString(),
            ["search"] = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            ["sort"] = query.Sort.ToString(),
            ["page"] = Math.Max(1, query.Page).ToString(),
            ["pageSize"] = Math.Clamp(query.PageSize, 1, 100).ToString(),
            ["stock"] = query.Stock == StockFilter.All ? null : query.Stock.ToString(),
            ["hasPromotion"] = query.HasPromotion?.ToString().ToLowerInvariant()
        };
        var uri = QueryHelpers.AddQueryString("api/products", parameters.Where(p => p.Value is not null));
        return SendGetAsync<PagedResponse<ProductListItemDto>>(uri, ct);
    }

    public Task<ApiResult<ProductDto>> GetProductAsync(Guid id, CancellationToken ct = default) =>
        SendGetAsync<ProductDto>($"api/products/{id}", ct);

    private async Task<ApiResult<T>> SendGetAsync<T>(string uri, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(uri, ct);
            return await ApiResult.ReadAsync<T>(response, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException
                                   or Polly.Timeout.TimeoutRejectedException
                                   or Polly.CircuitBreaker.BrokenCircuitException
                                   || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Shop API public catalog request GET {Uri} failed", uri);
            return ApiError.Unavailable;
        }
    }
}
