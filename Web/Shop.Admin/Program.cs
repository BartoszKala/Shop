using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Shop.Admin.Api;
using Shop.Admin.Auth;
using Shop.Admin.Components;
using Shop.Admin.Components.Shared;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Osobna izolacja kluczy DataProtection niż w sklepie klienta (cookie nie są wymienne między aplikacjami)
builder.Services.AddDataProtection()
    .SetApplicationName("Shop.Admin");

// Krótsza, rygorystyczna sesja wyłącznie dla roli Admin
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "__Host-shop.admin.auth";
        options.Cookie.Path = "/";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
        options.SlidingExpiration = true;
        options.LoginPath = "/account/login";
        options.AccessDeniedPath = "/account/access-denied";
        options.Events.OnValidatePrincipal = async context =>
        {
            var sessionId = context.Principal?.FindFirst(ShopClaims.SessionId)?.Value;
            var isAdmin = context.Principal?.IsInRole(ShopClaims.AdminRole) == true;
            var tokenStore = context.HttpContext.RequestServices.GetRequiredService<TokenStore>();
            if (!isAdmin || sessionId is null || !tokenStore.Contains(sessionId))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = "__Host-shop.admin.antiforgery";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TokenStore>();
builder.Services.AddScoped<AccessTokenProvider>();
builder.Services.AddScoped<AdminFilterStateStore>();
builder.Services.AddHttpClient<IdentityApiClient>(client => client.BaseAddress = new Uri("https+http://identity-api"));
builder.Services.AddHttpClient<AccountApiClient>(client => client.BaseAddress = new Uri("https+http://identity-api"));
builder.Services.AddHttpClient<ShopApiClient>(client => client.BaseAddress = new Uri("https+http://shop-api"));
builder.Services.AddHttpClient("shop-media", client => client.BaseAddress = new Uri("https+http://shop-api"));

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
    {
        options.KnownProxies.Add(IPAddress.Parse(proxy));
    }
});

var allowedNetworks = ParseAllowedNetworks(builder.Configuration.GetSection("AdminSecurity:AllowedIpAddresses").Get<string[]>() ?? []);

var app = builder.Build();

app.UseForwardedHeaders();

// Allowlista IP dla panelu admina (poza /health i /alive dla Aspire / orkiestratora)
app.Use(async (ctx, next) =>
{
    if (allowedNetworks.Count > 0
        && !ctx.Request.Path.StartsWithSegments("/health")
        && !ctx.Request.Path.StartsWithSegments("/alive"))
    {
        var remoteIp = ctx.Connection.RemoteIpAddress;
        if (remoteIp is null || !IsIpAllowed(remoteIp, allowedNetworks))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }

    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "no-referrer";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
    ctx.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        "script-src 'self' 'unsafe-inline'; " +
        "style-src 'self' 'unsafe-inline'; " +
        "img-src 'self' data: https: http:; " +
        "font-src 'self' data:; " +
        "connect-src 'self' wss: ws:; " +
        "frame-ancestors 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'";

    if (!ctx.Request.Path.StartsWithSegments("/lib")
        && !ctx.Request.Path.StartsWithSegments("/_framework")
        && !ctx.Request.Path.StartsWithSegments("/media"))
    {
        ctx.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
        ctx.Response.Headers["Pragma"] = "no-cache";
    }

    await next();
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseRequestLocalization("pl-PL");

app.UseAuthentication();
app.UseAuthorization();

// Zamknięcie obwodu Blazor Server (_blazor) wyłącznie dla uwierzytelnionego administratora
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/_blazor")
        && !(ctx.User.Identity?.IsAuthenticated == true && ctx.User.IsInRole(ShopClaims.AdminRole)))
    {
        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    await next();
});

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapPost("/account/logout", async (HttpContext context, TokenStore tokenStore, IdentityApiClient identityApi, [FromForm] string? returnUrl) =>
{
    if (context.User.FindFirst(ShopClaims.SessionId)?.Value is { } sessionId && tokenStore.Remove(sessionId) is { } session)
    {
        await identityApi.LogoutAsync(session.Tokens.RefreshToken, ClientInfo.From(context), context.RequestAborted);
    }

    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    var safeReturn = returnUrl is { Length: > 0 } url
                     && url.StartsWith('/')
                     && !url.StartsWith("//")
                     && !url.StartsWith("/\\")
        ? $"~{url}"
        : "~/account/login";
    return TypedResults.LocalRedirect(safeReturn);
}).AllowAnonymous();

app.MapGet("/media/products/{fileName}", async (string fileName, IHttpClientFactory httpClientFactory, HttpContext context, CancellationToken ct) =>
{
    var match = Regex.Match(fileName, @"^[a-f0-9]{32}\.(jpg|png|webp|gif)$");
    if (!match.Success)
    {
        return Results.NotFound();
    }

    var client = httpClientFactory.CreateClient("shop-media");
    using var response = await client.GetAsync($"api/media/products/{fileName}", ct);
    if (!response.IsSuccessStatusCode)
    {
        return Results.NotFound();
    }

    var contentType = response.Content.Headers.ContentType?.MediaType ?? match.Groups[1].Value switch
    {
        "jpg" => "image/jpeg",
        "png" => "image/png",
        "webp" => "image/webp",
        "gif" => "image/gif",
        _ => "application/octet-stream"
    };
    var bytes = await response.Content.ReadAsByteArrayAsync(ct);
    context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
    return Results.Bytes(bytes, contentType);
}).AllowAnonymous();

app.MapDefaultEndpoints();

app.Run();

static List<System.Net.IPNetwork> ParseAllowedNetworks(string[] entries)
{
    var list = new List<System.Net.IPNetwork>();
    foreach (var raw in entries)
    {
        var value = raw?.Trim();
        if (string.IsNullOrEmpty(value)) continue;

        if (System.Net.IPNetwork.TryParse(value, out var cidr))
        {
            list.Add(cidr);
        }
        else if (IPAddress.TryParse(value, out var ip))
        {
            var normalized = ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
            var prefix = normalized.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128;
            list.Add(new System.Net.IPNetwork(normalized, prefix));
        }
    }

    return list;
}

static bool IsIpAllowed(IPAddress remoteIp, List<System.Net.IPNetwork> networks)
{
    var ip = remoteIp.IsIPv4MappedToIPv6 ? remoteIp.MapToIPv4() : remoteIp;
    foreach (var network in networks)
    {
        if (network.Contains(ip))
        {
            return true;
        }
    }

    return false;
}
