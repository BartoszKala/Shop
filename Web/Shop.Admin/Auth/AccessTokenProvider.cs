using Microsoft.AspNetCore.Components.Authorization;

namespace Shop.Admin.Auth;

/// <summary>Zwraca ważny access token bieżącego użytkownika, w razie potrzeby odświeżając go w IdentityService.</summary>
public sealed class AccessTokenProvider(
    AuthenticationStateProvider authenticationState,
    TokenStore tokenStore,
    IdentityApiClient identityApi,
    TimeProvider timeProvider,
    ILogger<AccessTokenProvider> logger)
{
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(1);

    public async Task<string?> GetAsync(CancellationToken ct)
    {
        var user = (await authenticationState.GetAuthenticationStateAsync()).User;
        var sessionId = user.FindFirst(ShopClaims.SessionId)?.Value;
        if (sessionId is null || !tokenStore.TryGet(sessionId, out var session))
        {
            return null;
        }
        if (!IsExpiring(session.Tokens))
        {
            return session.Tokens.AccessToken;
        }

        await session.RefreshLock.WaitAsync(ct);
        try
        {
            if (!IsExpiring(session.Tokens))
            {
                return session.Tokens.AccessToken;
            }

            var refreshed = await identityApi.RefreshAsync(session.Tokens.RefreshToken, session.Client, ct);
            if (!refreshed.IsSuccess)
            {
                if (refreshed.Error.Status != StatusCodes.Status401Unauthorized)
                {
                    // Chwilowa awaria IdentityService nie może wylogować użytkownika
                    throw new HttpRequestException($"Token refresh failed: {refreshed.Error.Message}");
                }

                logger.LogInformation("Refresh token rejected ({Code}), session {SessionId} ends", refreshed.Error.Code, sessionId);
                tokenStore.Remove(sessionId);
                return null;
            }

            session.Tokens = refreshed.Value;
            return session.Tokens.AccessToken;
        }
        finally
        {
            session.RefreshLock.Release();
        }
    }

    private bool IsExpiring(AuthTokens tokens) => tokens.AccessTokenExpiresAt - RefreshMargin <= timeProvider.GetUtcNow();
}
