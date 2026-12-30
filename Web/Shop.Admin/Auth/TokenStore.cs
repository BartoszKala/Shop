using System.Collections.Concurrent;

namespace Shop.Admin.Auth;

/// <summary>
/// Tokeny zalogowanych użytkowników trzymane po stronie serwera (w cookie jest tylko Id sesji – claim <c>sid</c>).
/// Dzięki temu odświeżanie odbywa się w jednym miejscu, także z poziomu obwodu Blazor Server, gdzie nie da się
/// nadpisać cookie. Pamięć procesu: po restarcie użytkownicy logują się ponownie, a kilka instancji wymaga
/// wspólnego magazynu (np. Redis).
/// </summary>
public sealed class TokenStore
{
    private readonly ConcurrentDictionary<string, TokenSession> _sessions = new();

    public void Set(string sessionId, AuthTokens tokens, ClientInfo client) => _sessions[sessionId] = new TokenSession(tokens, client);

    public bool TryGet(string sessionId, out TokenSession session) => _sessions.TryGetValue(sessionId, out session!);

    public bool Contains(string sessionId) => _sessions.ContainsKey(sessionId);

    public TokenSession? Remove(string sessionId) => _sessions.TryRemove(sessionId, out var session) ? session : null;
}

public sealed class TokenSession(AuthTokens tokens, ClientInfo client)
{
    public AuthTokens Tokens { get; set; } = tokens;

    /// <summary>IP i User-Agent przeglądarki z chwili logowania – przekazywane do IdentityService przy odświeżaniu tokenu.</summary>
    public ClientInfo Client { get; } = client;

    /// <summary>Jeden refresh naraz – IdentityService traktuje ponowne użycie wymienionego tokenu jako kradzież.</summary>
    public SemaphoreSlim RefreshLock { get; } = new(1, 1);
}
