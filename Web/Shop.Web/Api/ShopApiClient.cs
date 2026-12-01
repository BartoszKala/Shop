using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using Shop.Web.Auth;

namespace Shop.Web.Api;

/// <summary>
/// Klient Shop API. Typowany HttpClient jest tworzony w zakresie obwodu Blazora, więc ma dostęp do zalogowanego
/// użytkownika – token dokładamy tutaj, a nie w DelegatingHandler (ten działa w osobnym zakresie DI).
/// </summary>
public sealed class ShopApiClient(HttpClient http, AccessTokenProvider accessTokens, ILogger<ShopApiClient> logger)
{
    public Task<ApiResult<IReadOnlyList<CategoryDto>>> GetCategoriesAsync(CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<CategoryDto>>(HttpMethod.Get, "api/categories", ct: ct);

    public Task<ApiResult<CategoryDto>> GetCategoryAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<CategoryDto>(HttpMethod.Get, $"api/categories/{id}", ct: ct);

    public Task<ApiResult<CategoryDto>> CreateCategoryAsync(CategoryForm form, CancellationToken ct = default) =>
        SendAsync<CategoryDto>(HttpMethod.Post, "api/admin/categories", ToRequest(form), ct);

    public Task<ApiResult<CategoryDto>> UpdateCategoryAsync(Guid id, CategoryForm form, CancellationToken ct = default) =>
        SendAsync<CategoryDto>(HttpMethod.Put, $"api/admin/categories/{id}", ToRequest(form), ct);

    public Task<ApiResult> DeleteCategoryAsync(Guid id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"api/admin/categories/{id}", ct);

    public Task<ApiResult<PagedResponse<ProductListItemDto>>> SearchProductsAsync(ProductQuery query, CancellationToken ct = default)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["categoryId"] = query.CategoryId?.ToString(),
            ["search"] = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            ["sort"] = query.Sort.ToString(),
            ["page"] = query.Page.ToString(),
            ["pageSize"] = query.PageSize.ToString()
        };
        var uri = QueryHelpers.AddQueryString("api/admin/products", parameters.Where(p => p.Value is not null));
        return SendAsync<PagedResponse<ProductListItemDto>>(HttpMethod.Get, uri, ct: ct);
    }

    public Task<ApiResult<ProductDto>> GetProductAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<ProductDto>(HttpMethod.Get, $"api/admin/products/{id}", ct: ct);

    public Task<ApiResult<ProductDto>> CreateProductAsync(ProductForm form, CancellationToken ct = default) =>
        SendAsync<ProductDto>(HttpMethod.Post, "api/admin/products", ToCreateRequest(form), ct);

    /// <summary>Bez stanu magazynowego – ten zmienia tylko <see cref="AdjustStockAsync"/>.</summary>
    public Task<ApiResult<ProductDto>> UpdateProductAsync(Guid id, ProductForm form, CancellationToken ct = default) =>
        SendAsync<ProductDto>(HttpMethod.Put, $"api/admin/products/{id}", ToUpdateRequest(form), ct);

    public Task<ApiResult<ProductDto>> AdjustStockAsync(Guid id, int delta, CancellationToken ct = default) =>
        SendAsync<ProductDto>(HttpMethod.Post, $"api/admin/products/{id}/stock-adjustments", new { delta }, ct);

    public Task<ApiResult> DeleteProductAsync(Guid id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"api/admin/products/{id}", ct);

    public Task<ApiResult<PagedResponse<OrderSummaryDto>>> SearchOrdersAsync(
        OrderStatus? status, int page, int pageSize, CancellationToken ct = default)
    {
        var uri = $"api/admin/orders?page={page}&pageSize={pageSize}" + (status is { } s ? $"&status={s}" : "");
        return SendAsync<PagedResponse<OrderSummaryDto>>(HttpMethod.Get, uri, ct: ct);
    }

    public Task<ApiResult<OrderDto>> GetOrderAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<OrderDto>(HttpMethod.Get, $"api/admin/orders/{id}", ct: ct);

    /// <summary>Każde przejście statusu to osobna akcja biznesowa w Shop API (mark-paid, ship, mark-delivered, cancel).</summary>
    public Task<ApiResult<OrderDto>> ChangeOrderStatusAsync(Guid id, OrderStatus status, CancellationToken ct = default)
    {
        var action = status switch
        {
            OrderStatus.Paid => "mark-paid",
            OrderStatus.Shipped => "ship",
            OrderStatus.Delivered => "mark-delivered",
            OrderStatus.Cancelled => "cancel",
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "No action leads to this status.")
        };
        return SendAsync<OrderDto>(HttpMethod.Post, $"api/admin/orders/{id}/{action}", ct: ct);
    }

    private async Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string uri, object? body = null, CancellationToken ct = default)
    {
        using var response = await SendRawAsync(method, uri, body, ct);
        return response is null ? ApiError.SessionExpired : await ApiResult.ReadAsync<T>(response, ct);
    }

    private async Task<ApiResult> SendAsync(HttpMethod method, string uri, CancellationToken ct)
    {
        using var response = await SendRawAsync(method, uri, null, ct);
        return response is null ? ApiError.SessionExpired : await ApiResult.ReadAsync(response, ct);
    }

    /// <summary>Zwraca null, gdy nie ma ważnej sesji (wtedy nie wysyłamy żądania).</summary>
    private async Task<HttpResponseMessage?> SendRawAsync(HttpMethod method, string uri, object? body, CancellationToken ct)
    {
        try
        {
            var token = await accessTokens.GetAsync(ct);
            if (token is null)
            {
                return null;
            }

            using var request = new HttpRequestMessage(method, uri);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: ApiJson.Options);
            }

            return await http.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Shop API request {Method} {Uri} failed", method, uri);
            return new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable);
        }
    }

    private static object ToRequest(CategoryForm form) => new
    {
        name = form.Name.Trim(),
        slug = string.IsNullOrWhiteSpace(form.Slug) ? null : form.Slug.Trim(),
        description = form.Description
    };

    private static object ToCreateRequest(ProductForm form) => new
    {
        categoryId = form.CategoryId,
        name = form.Name.Trim(),
        description = form.Description,
        price = form.Price,
        stock = form.Stock,
        imageUrl = string.IsNullOrWhiteSpace(form.ImageUrl) ? null : form.ImageUrl.Trim(),
        isActive = form.IsActive
    };

    private static object ToUpdateRequest(ProductForm form) => new
    {
        categoryId = form.CategoryId,
        name = form.Name.Trim(),
        description = form.Description,
        price = form.Price,
        imageUrl = string.IsNullOrWhiteSpace(form.ImageUrl) ? null : form.ImageUrl.Trim(),
        isActive = form.IsActive
    };
}
