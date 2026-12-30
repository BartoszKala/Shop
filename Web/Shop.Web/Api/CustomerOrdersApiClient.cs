using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Shop.Web.Auth;

namespace Shop.Web.Api;

/// <summary>Klient zamówień zalogowanego klienta w Shop API (/api/orders).</summary>
public sealed class CustomerOrdersApiClient(
    HttpClient http,
    AccessTokenProvider accessTokens,
    ILogger<CustomerOrdersApiClient> logger)
{
    public Task<ApiResult<OrderPreviewDto>> PreviewOrderAsync(
        IReadOnlyList<CartOrderLine> items,
        IReadOnlyList<string> promoCodes,
        CancellationToken ct = default)
    {
        var codes = NormalizeCodes(promoCodes);
        return SendAsync<OrderPreviewDto>(HttpMethod.Post, "api/orders/preview", new
        {
            items = items.Select(i => new { productId = i.ProductId, quantity = i.Quantity }).ToList(),
            promoCodes = codes.Count > 0 ? codes : null
        }, idempotencyKey: null, ct);
    }

    public Task<ApiResult<OrderDto>> PlaceOrderAsync(
        CustomerCheckoutForm form,
        IReadOnlyList<CartOrderLine> items,
        IReadOnlyList<string> promoCodes,
        string? idempotencyKey,
        CancellationToken ct = default)
    {
        var codes = NormalizeCodes(promoCodes);
        return SendAsync<OrderDto>(HttpMethod.Post, "api/orders", new
        {
            items = items.Select(i => new { productId = i.ProductId, quantity = i.Quantity }).ToList(),
            shippingAddress = new
            {
                recipient = form.Recipient.Trim(),
                street = form.Street.Trim(),
                postalCode = form.PostalCode.Trim(),
                city = form.City.Trim(),
                phone = form.Phone.Trim()
            },
            promoCode = codes.Count == 1 ? codes[0] : null,
            promoCodes = codes.Count > 0 ? codes : null
        }, idempotencyKey, ct);
    }

    public Task<ApiResult<PagedResponse<OrderSummaryDto>>> GetMyOrdersAsync(
        int page = 1, int pageSize = 10, CancellationToken ct = default) =>
        SendAsync<PagedResponse<OrderSummaryDto>>(
            HttpMethod.Get, $"api/orders?page={Math.Max(1, page)}&pageSize={Math.Clamp(pageSize, 1, 100)}", null, null, ct);

    public Task<ApiResult<OrderDto>> GetMyOrderAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<OrderDto>(HttpMethod.Get, $"api/orders/{id}", null, null, ct);

    public Task<ApiResult<OrderDto>> CancelMyOrderAsync(Guid id, CancellationToken ct = default) =>
        SendAsync<OrderDto>(HttpMethod.Post, $"api/orders/{id}/cancel", null, null, ct);

    private static List<string> NormalizeCodes(IReadOnlyList<string> promoCodes) =>
        promoCodes
            .Select(c => c.Trim())
            .Where(c => c.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private async Task<ApiResult<T>> SendAsync<T>(
        HttpMethod method, string uri, object? body, string? idempotencyKey, CancellationToken ct)
    {
        using var response = await SendRawAsync(method, uri, body, idempotencyKey, ct);
        return response is null ? ApiError.SessionExpired : await ApiResult.ReadAsync<T>(response, ct);
    }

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
            logger.LogWarning(ex, "Shop API customer order request {Method} {Uri} failed", method, uri);
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }
    }
}
