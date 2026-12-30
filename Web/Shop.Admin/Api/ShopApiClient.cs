using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.WebUtilities;
using Shop.Admin.Auth;

namespace Shop.Admin.Api;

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
            ["pageSize"] = query.PageSize.ToString(),
            ["isActive"] = query.IsActive?.ToString().ToLowerInvariant(),
            ["stock"] = query.Stock == StockFilter.All ? null : query.Stock.ToString(),
            ["hasPromotion"] = query.HasPromotion?.ToString().ToLowerInvariant()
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

    public async Task<ApiResult<UploadedMediaDto>> UploadProductImageAsync(
        Stream stream, string fileName, string contentType, CancellationToken ct = default)
    {
        try
        {
            var token = await accessTokens.GetAsync(ct);
            if (token is null)
            {
                return ApiError.SessionExpired;
            }

            using var content = new MultipartFormDataContent();
            using var fileContent = new StreamContent(stream);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(
                string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType);
            content.Add(fileContent, "file", fileName);

            using var request = new HttpRequestMessage(HttpMethod.Post, "api/admin/media/products")
            {
                Content = content
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await http.SendAsync(request, ct);
            return await ApiResult.ReadAsync<UploadedMediaDto>(response, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException
                                   or Polly.Timeout.TimeoutRejectedException
                                   or Polly.CircuitBreaker.BrokenCircuitException
                                   || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Shop API media upload failed");
            return ApiError.Unavailable;
        }
    }

    public Task<ApiResult<PagedResponse<OrderSummaryDto>>> SearchOrdersAsync(
        OrderStatus? status, int page, int pageSize, string? search = null, OrderSort sort = OrderSort.Newest, CancellationToken ct = default)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["status"] = status?.ToString(),
            ["search"] = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            ["sort"] = sort.ToString(),
            ["page"] = page.ToString(),
            ["pageSize"] = pageSize.ToString()
        };
        var uri = QueryHelpers.AddQueryString("api/admin/orders", parameters.Where(p => p.Value is not null));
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

    public Task<ApiResult<OrderDto>> PlaceOrderAsync(CreateOrderForm form, string? idempotencyKey = null, CancellationToken ct = default) =>
        SendAsync<OrderDto>(HttpMethod.Post, "api/admin/orders", ToPlaceOrderRequest(form), idempotencyKey, ct);

    public Task<ApiResult<OrderDto>> ApplyAdminDiscountAsync(Guid id, decimal amount, string? reason, CancellationToken ct = default) =>
        SendAsync<OrderDto>(HttpMethod.Post, $"api/admin/orders/{id}/discount", new
        {
            amount,
            reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()
        }, ct);

    public Task<ApiResult<AdminDashboardDto>> GetDashboardAsync(CancellationToken ct = default) =>
        SendAsync<AdminDashboardDto>(HttpMethod.Get, "api/admin/dashboard", ct: ct);

    public Task<ApiResult<IReadOnlyList<DiscountCodeDto>>> GetDiscountCodesAsync(CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<DiscountCodeDto>>(HttpMethod.Get, "api/admin/discount-codes", ct: ct);

    public Task<ApiResult<DiscountCodeDto>> GetDiscountCodeAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<DiscountCodeDto>(HttpMethod.Get, $"api/admin/discount-codes/{id}", ct: ct);

    public Task<ApiResult<DiscountCodeDto>> CreateDiscountCodeAsync(DiscountCodeForm form, CancellationToken ct = default) =>
        SendAsync<DiscountCodeDto>(HttpMethod.Post, "api/admin/discount-codes", ToDiscountCodeRequest(form), ct);

    public Task<ApiResult<DiscountCodeDto>> UpdateDiscountCodeAsync(Guid id, DiscountCodeForm form, CancellationToken ct = default) =>
        SendAsync<DiscountCodeDto>(HttpMethod.Put, $"api/admin/discount-codes/{id}", ToDiscountCodeRequest(form), ct);

    public Task<ApiResult> DeleteDiscountCodeAsync(Guid id, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"api/admin/discount-codes/{id}", ct);

    public Task<ApiResult<ProductTrendsDto>> GetProductTrendsAsync(
        int? year,
        bool allYears,
        Guid? categoryId,
        IReadOnlyList<Guid> productIds,
        int leadTimeDays = 21,
        CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"allYears={(allYears ? "true" : "false")}",
            $"leadTimeDays={Math.Clamp(leadTimeDays, 1, 90)}"
        };
        if (!allYears && year is { } y)
        {
            query.Add($"year={y}");
        }
        if (categoryId is { } cid)
        {
            query.Add($"categoryId={cid}");
        }
        foreach (var pid in productIds.Distinct().Take(5))
        {
            query.Add($"productIds={pid}");
        }

        return SendAsync<ProductTrendsDto>(HttpMethod.Get, "api/admin/dashboard/trends?" + string.Join('&', query), ct: ct);
    }

    private Task<ApiResult<T>> SendAsync<T>(HttpMethod method, string uri, object? body = null, CancellationToken ct = default) =>
        SendAsync<T>(method, uri, body, idempotencyKey: null, ct);

    private async Task<ApiResult<T>> SendAsync<T>(
        HttpMethod method, string uri, object? body, string? idempotencyKey, CancellationToken ct)
    {
        using var response = await SendRawAsync(method, uri, body, idempotencyKey, ct);
        return response is null ? ApiError.SessionExpired : await ApiResult.ReadAsync<T>(response, ct);
    }

    private async Task<ApiResult> SendAsync(HttpMethod method, string uri, CancellationToken ct)
    {
        using var response = await SendRawAsync(method, uri, null, null, ct);
        return response is null ? ApiError.SessionExpired : await ApiResult.ReadAsync(response, ct);
    }

    /// <summary>Zwraca null, gdy nie ma ważnej sesji (wtedy nie wysyłamy żądania).</summary>
    private async Task<HttpResponseMessage?> SendRawAsync(
        HttpMethod method, string uri, object? body, string? idempotencyKey, CancellationToken ct)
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
            if (!string.IsNullOrWhiteSpace(idempotencyKey))
            {
                request.Headers.TryAddWithoutValidation("Idempotency-Key", idempotencyKey);
            }
            if (body is not null)
            {
                request.Content = JsonContent.Create(body, options: ApiJson.Options);
            }

            return await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException
                                   or Polly.Timeout.TimeoutRejectedException
                                   or Polly.CircuitBreaker.BrokenCircuitException
                                   || (ex is TaskCanceledException && !ct.IsCancellationRequested))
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

    private static object ToCreateRequest(ProductForm form)
    {
        var images = form.ImageUrls
            .Where(u => !string.IsNullOrWhiteSpace(u))
            .Select(u => u.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return new
        {
            categoryId = form.CategoryId,
            name = form.Name.Trim(),
            description = form.Description,
            price = form.Price,
            stock = form.Stock,
            imageUrl = images.FirstOrDefault(),
            imageUrls = images,
            isActive = form.IsActive,
            promotionType = form.PromotionType,
            promotionDiscountPercent = form.PromotionType == PromotionType.None ? null : form.PromotionDiscountPercent,
            promotionCode = form.PromotionType == PromotionType.PromoCode && !string.IsNullOrWhiteSpace(form.PromotionCode)
                ? form.PromotionCode.Trim()
                : null,
            promotionStartsAt = form.PromotionType == PromotionType.None ? null : ToUtcOffset(form.PromotionStartsAt),
            promotionEndsAt = form.PromotionType == PromotionType.None ? null : ToUtcOffset(form.PromotionEndsAt)
        };
    }

    private static object ToUpdateRequest(ProductForm form)
    {
        var images = form.ImageUrls
            .Where(u => !string.IsNullOrWhiteSpace(u))
            .Select(u => u.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return new
        {
            categoryId = form.CategoryId,
            name = form.Name.Trim(),
            description = form.Description,
            price = form.Price,
            imageUrl = images.FirstOrDefault(),
            imageUrls = images,
            isActive = form.IsActive,
            promotionType = form.PromotionType,
            promotionDiscountPercent = form.PromotionType == PromotionType.None ? null : form.PromotionDiscountPercent,
            promotionCode = form.PromotionType == PromotionType.PromoCode && !string.IsNullOrWhiteSpace(form.PromotionCode)
                ? form.PromotionCode.Trim()
                : null,
            promotionStartsAt = form.PromotionType == PromotionType.None ? null : ToUtcOffset(form.PromotionStartsAt),
            promotionEndsAt = form.PromotionType == PromotionType.None ? null : ToUtcOffset(form.PromotionEndsAt)
        };
    }

    private static DateTimeOffset? ToUtcOffset(DateTime? dt) =>
        dt is { } value ? new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Local)).ToUniversalTime() : null;

    private static object ToPlaceOrderRequest(CreateOrderForm form)
    {
        var allCodes = form.PromoCodes
            .Concat(string.IsNullOrWhiteSpace(form.PromoCode) ? [] : [form.PromoCode])
            .Select(c => c.Trim())
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new
        {
            items = form.Items
                .Where(i => i.ProductId is not null)
                .Select(i => new { productId = i.ProductId!.Value, quantity = i.Quantity })
                .ToList(),
            shippingAddress = new
            {
                recipient = form.Recipient.Trim(),
                street = form.Street.Trim(),
                postalCode = form.PostalCode.Trim(),
                city = form.City.Trim(),
                phone = form.Phone.Trim()
            },
            customerEmail = string.IsNullOrWhiteSpace(form.CustomerEmail) ? null : form.CustomerEmail.Trim(),
            promoCode = allCodes.Count == 1 ? allCodes[0] : null,
            promoCodes = allCodes.Count > 0 ? allCodes : null,
            adminDiscount = form.AdminDiscount,
            adminDiscountReason = string.IsNullOrWhiteSpace(form.AdminDiscountReason) ? null : form.AdminDiscountReason.Trim()
        };
    }

    private static object ToDiscountCodeRequest(DiscountCodeForm form) => new
    {
        code = string.IsNullOrWhiteSpace(form.Code) ? null : form.Code.Trim(),
        discountType = form.DiscountType,
        discountValue = form.DiscountValue,
        maxUses = form.MaxUses,
        assignedEmail = string.IsNullOrWhiteSpace(form.AssignedEmail) ? null : form.AssignedEmail.Trim(),
        startsAt = ToUtcOffset(form.StartsAt),
        endsAt = ToUtcOffset(form.EndsAt),
        isActive = form.IsActive,
        note = string.IsNullOrWhiteSpace(form.Note) ? null : form.Note.Trim()
    };
}
