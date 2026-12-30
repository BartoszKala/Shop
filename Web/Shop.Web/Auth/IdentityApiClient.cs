using System.Net.Http.Json;
using Shop.Web.Api;

namespace Shop.Web.Auth;

public sealed record AuthTokens(
    string AccessToken,
    DateTimeOffset AccessTokenExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt);

public sealed record LoginResult(bool RequiresTwoFactor, string? TwoFactorToken, AuthTokens? Tokens);

/// <summary>Klient /api/auth IdentityService. Wywoływany po stronie serwera Shop.Web, więc przekazuje IP i User-Agent przeglądarki.</summary>
public sealed class IdentityApiClient(HttpClient http, ILogger<IdentityApiClient> logger)
{
    public Task<ApiResult<LoginResult>> LoginAsync(string email, string password, ClientInfo client, CancellationToken ct) =>
        PostAsync<LoginResult>("api/auth/login", new { email, password }, client, ct);

    public Task<ApiResult<LoginResult>> LoginWithTwoFactorAsync(string twoFactorToken, string code, ClientInfo client, CancellationToken ct) =>
        PostAsync<LoginResult>("api/auth/login/2fa", new { twoFactorToken, code }, client, ct);

    public Task<ApiResult<LoginResult>> LoginWithRecoveryCodeAsync(
        string twoFactorToken, string recoveryCode, ClientInfo client, CancellationToken ct) =>
        PostAsync<LoginResult>("api/auth/login/recovery-code", new { twoFactorToken, recoveryCode }, client, ct);

    public Task<ApiResult<MessageDto>> ConfirmEmailChangeAsync(
        Guid userId, string email, string code, ClientInfo client, CancellationToken ct) =>
        PostAsync<MessageDto>("api/account/confirm-email-change", new { userId, email, code }, client, ct);

    public Task<ApiResult<MessageDto>> RegisterAsync(
        string email,
        string password,
        string? firstName,
        string? lastName,
        bool acceptTerms,
        bool marketingConsent,
        ClientInfo client,
        CancellationToken ct) =>
        PostAsync<MessageDto>("api/auth/register", new
        {
            email = email.Trim(),
            password,
            firstName = string.IsNullOrWhiteSpace(firstName) ? null : firstName.Trim(),
            lastName = string.IsNullOrWhiteSpace(lastName) ? null : lastName.Trim(),
            acceptTerms,
            marketingConsent
        }, client, ct);

    public Task<ApiResult<MessageDto>> ConfirmEmailAsync(Guid userId, string code, ClientInfo client, CancellationToken ct) =>
        PostAsync<MessageDto>("api/auth/confirm-email", new { userId, code }, client, ct);

    public Task<ApiResult<MessageDto>> ResendConfirmationAsync(string email, ClientInfo client, CancellationToken ct) =>
        PostAsync<MessageDto>("api/auth/resend-confirmation", new { email = email.Trim() }, client, ct);

    public Task<ApiResult<MessageDto>> ForgotPasswordAsync(string email, ClientInfo client, CancellationToken ct) =>
        PostAsync<MessageDto>("api/auth/forgot-password", new { email = email.Trim() }, client, ct);

    public Task<ApiResult<MessageDto>> ResetPasswordAsync(
        string email, string code, string newPassword, ClientInfo client, CancellationToken ct) =>
        PostAsync<MessageDto>("api/auth/reset-password", new { email = email.Trim(), code, newPassword }, client, ct);

    /// <summary>
    /// Odświeżenie z obwodu Blazora nie ma dostępu do żądania HTTP, więc <paramref name="client"/> to dane zapamiętane
    /// przy logowaniu. Bez nich IdentityService policzyłby odświeżenia wszystkich użytkowników do jednego limitu (IP Shop.Web).
    /// </summary>
    public Task<ApiResult<AuthTokens>> RefreshAsync(string refreshToken, ClientInfo client, CancellationToken ct) =>
        PostAsync<AuthTokens>("api/auth/refresh", new { refreshToken }, client, ct);

    /// <summary>Unieważnia sesję w IdentityService; niedostępność serwisu nie blokuje wylogowania z Shop.Web.</summary>
    public async Task LogoutAsync(string refreshToken, ClientInfo client, CancellationToken ct)
    {
        try
        {
            using var request = CreateRequest("api/auth/logout", new { refreshToken }, client);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Revoking the session in IdentityService returned {StatusCode}", (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException
                                   or Polly.Timeout.TimeoutRejectedException
                                   or Polly.CircuitBreaker.BrokenCircuitException
                                   || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Revoking the session in IdentityService failed");
        }
    }

    private async Task<ApiResult<T>> PostAsync<T>(string uri, object body, ClientInfo client, CancellationToken ct)
    {
        using var request = CreateRequest(uri, body, client);
        try
        {
            using var response = await http.SendAsync(request, ct);
            return await ApiResult.ReadAsync<T>(response, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException
                                   or Polly.Timeout.TimeoutRejectedException
                                   or Polly.CircuitBreaker.BrokenCircuitException
                                   || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "IdentityService request {Uri} failed", uri);
            return ApiError.Unavailable;
        }
    }

    /// <summary>IdentityService ufa X-Forwarded-For tylko od znanych proxy (Shop.Web musi być w jego <c>KnownProxies</c>).</summary>
    private static HttpRequestMessage CreateRequest(string uri, object body, ClientInfo client)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, uri) { Content = JsonContent.Create(body, options: ApiJson.Options) };
        if (client.IpAddress is { } ip)
        {
            request.Headers.Add("X-Forwarded-For", ip);
        }
        if (client.UserAgent is { } userAgent)
        {
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
        }

        return request;
    }
}

public sealed record ClientInfo(string? IpAddress, string? UserAgent)
{
    public static ClientInfo From(HttpContext context) =>
        new(context.Connection.RemoteIpAddress?.ToString(), context.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null);
}
