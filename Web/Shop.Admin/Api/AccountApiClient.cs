using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Shop.Admin.Auth;

namespace Shop.Admin.Api;

public sealed class AccountApiClient(
    HttpClient http,
    AccessTokenProvider accessTokens,
    TokenStore tokenStore,
    AuthenticationStateProvider authState,
    ILogger<AccountApiClient> logger)
{
    public Task<ApiResult<UserProfileDto>> GetProfileAsync(CancellationToken ct = default) =>
        SendAsync<UserProfileDto>(HttpMethod.Get, "api/account/me", ct: ct);

    public Task<ApiResult<UserProfileDto>> UpdateProfileAsync(ProfileForm form, CancellationToken ct = default) =>
        SendAsync<UserProfileDto>(HttpMethod.Put, "api/account/me", new
        {
            firstName = string.IsNullOrWhiteSpace(form.FirstName) ? null : form.FirstName.Trim(),
            lastName = string.IsNullOrWhiteSpace(form.LastName) ? null : form.LastName.Trim()
        }, ct);

    public async Task<ApiResult<AuthTokens>> ChangePasswordAsync(ChangePasswordForm form, CancellationToken ct = default)
    {
        var result = await SendAsync<AuthTokens>(HttpMethod.Post, "api/account/change-password", new
        {
            currentPassword = form.CurrentPassword,
            newPassword = form.NewPassword
        }, ct);

        if (result.IsSuccess)
        {
            var user = (await authState.GetAuthenticationStateAsync()).User;
            var sessionId = user.FindFirst(ShopClaims.SessionId)?.Value;
            if (sessionId is not null && tokenStore.TryGet(sessionId, out var session))
            {
                session.Tokens = result.Value;
            }
        }

        return result;
    }

    public Task<ApiResult<MessageDto>> ChangeEmailAsync(ChangeEmailForm form, CancellationToken ct = default) =>
        SendAsync<MessageDto>(HttpMethod.Post, "api/account/change-email", new
        {
            newEmail = form.NewEmail.Trim(),
            password = form.Password
        }, ct);

    public Task<ApiResult<TwoFactorStatusDto>> GetTwoFactorStatusAsync(CancellationToken ct = default) =>
        SendAsync<TwoFactorStatusDto>(HttpMethod.Get, "api/account/2fa", ct: ct);

    public Task<ApiResult<AuthenticatorSetupDto>> SetupAuthenticatorAsync(CancellationToken ct = default) =>
        SendAsync<AuthenticatorSetupDto>(HttpMethod.Post, "api/account/2fa/authenticator", ct: ct);

    public Task<ApiResult<RecoveryCodesDto>> EnableTwoFactorAsync(string code, CancellationToken ct = default) =>
        SendAsync<RecoveryCodesDto>(HttpMethod.Post, "api/account/2fa/enable", new { code }, ct);

    public Task<ApiResult<MessageDto>> DisableTwoFactorAsync(string password, CancellationToken ct = default) =>
        SendAsync<MessageDto>(HttpMethod.Post, "api/account/2fa/disable", new { password }, ct);

    public Task<ApiResult<RecoveryCodesDto>> RegenerateRecoveryCodesAsync(string password, CancellationToken ct = default) =>
        SendAsync<RecoveryCodesDto>(HttpMethod.Post, "api/account/2fa/recovery-codes", new { password }, ct);

    public Task<ApiResult<IReadOnlyList<SessionDto>>> GetSessionsAsync(CancellationToken ct = default) =>
        SendAsync<IReadOnlyList<SessionDto>>(HttpMethod.Get, "api/account/sessions", ct: ct);

    public Task<ApiResult> RevokeSessionAsync(Guid sessionId, CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, $"api/account/sessions/{sessionId}", ct);

    public Task<ApiResult> RevokeOtherSessionsAsync(CancellationToken ct = default) =>
        SendAsync(HttpMethod.Delete, "api/account/sessions", ct);

    public Task<ApiResult<PagedResponse<SecurityEventDto>>> GetSecurityEventsAsync(
        int page, int pageSize, CancellationToken ct = default) =>
        SendAsync<PagedResponse<SecurityEventDto>>(HttpMethod.Get, $"api/account/security-events?page={page}&pageSize={pageSize}", ct: ct);

    public Task<ApiResult<ConsentsDto>> GetConsentsAsync(CancellationToken ct = default) =>
        SendAsync<ConsentsDto>(HttpMethod.Get, "api/account/privacy/consents", ct: ct);

    public Task<ApiResult<ConsentsDto>> UpdateMarketingConsentAsync(bool granted, CancellationToken ct = default) =>
        SendAsync<ConsentsDto>(HttpMethod.Put, "api/account/privacy/consents/marketing", new { granted }, ct);

    public Task<ApiResult<ConsentsDto>> AcceptTermsAsync(CancellationToken ct = default) =>
        SendAsync<ConsentsDto>(HttpMethod.Post, "api/account/privacy/accept-terms", ct: ct);

    public async Task<ApiResult<(string FileName, string Json)>> ExportDataJsonAsync(CancellationToken ct = default)
    {
        using var response = await SendRawAsync(HttpMethod.Get, "api/account/privacy/export", null, ct);
        if (response is null)
        {
            return ApiError.SessionExpired;
        }
        if (!response.IsSuccessStatusCode)
        {
            var err = await ApiResult.ReadAsync(response, ct);
            return err.Error!;
        }

        var fileName = response.Content.Headers.ContentDisposition?.FileNameStar
                       ?? response.Content.Headers.ContentDisposition?.FileName?.Trim('"')
                       ?? $"moje-dane-{DateTime.UtcNow:yyyyMMdd}.json";
        var json = await response.Content.ReadAsStringAsync(ct);
        return ApiResult<(string FileName, string Json)>.Success((fileName, json));
    }

    public async Task<ApiResult<MessageDto>> DeleteAccountAsync(string password, CancellationToken ct = default)
    {
        var result = await SendAsync<MessageDto>(HttpMethod.Post, "api/account/privacy/delete-account", new { password }, ct);
        if (result.IsSuccess)
        {
            var user = (await authState.GetAuthenticationStateAsync()).User;
            var sessionId = user.FindFirst(ShopClaims.SessionId)?.Value;
            if (sessionId is not null)
            {
                tokenStore.Remove(sessionId);
            }
        }

        return result;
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

            var user = (await authState.GetAuthenticationStateAsync()).User;
            var sessionId = user.FindFirst(ShopClaims.SessionId)?.Value;
            if (sessionId is not null && tokenStore.TryGet(sessionId, out var session))
            {
                if (session.Client.IpAddress is { } ip)
                {
                    request.Headers.TryAddWithoutValidation("X-Forwarded-For", ip);
                }
                if (session.Client.UserAgent is { } ua)
                {
                    request.Headers.TryAddWithoutValidation("User-Agent", ua);
                }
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
            logger.LogWarning(ex, "IdentityService account request {Method} {Uri} failed", method, uri);
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }
    }
}
