using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Shop.Web.Api;
using Shop.Web.Auth;
using Shop.Web.Cart;
using Shop.Web.Components;
using Shop.Web.Favorites;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Osobna izolacja kluczy DataProtection niż w panelu administratora (Shop.Admin)
builder.Services.AddDataProtection()
    .SetApplicationName("Shop.Web");

// Shop.Web loguje się w IdentityService po stronie serwera; przeglądarka dostaje tylko cookie (tokeny zostają w TokenStore)
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "__Host-shop.auth";
        options.Cookie.Path = "/";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.LoginPath = "/account/login";
        options.AccessDeniedPath = "/account/access-denied";
        options.Events.OnValidatePrincipal = async context =>
        {
            var sessionId = context.Principal?.FindFirst(ShopClaims.SessionId)?.Value;
            var tokenStore = context.HttpContext.RequestServices.GetRequiredService<TokenStore>();
            if (sessionId is null || !tokenStore.Contains(sessionId))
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
    options.Cookie.Name = "__Host-shop.antiforgery";
    options.Cookie.Path = "/";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder.Services.AddMemoryCache();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TokenStore>();
builder.Services.AddScoped<AccessTokenProvider>();
builder.Services.AddScoped<CartService>();
builder.Services.AddScoped<FavoritesService>();
builder.Services.AddHttpClient<IdentityApiClient>(client => client.BaseAddress = new Uri("https+http://identity-api"));
builder.Services.AddHttpClient<AccountApiClient>(client => client.BaseAddress = new Uri("https+http://identity-api"));
builder.Services.AddHttpClient<CatalogApiClient>(client => client.BaseAddress = new Uri("https+http://shop-api"));
builder.Services.AddHttpClient<CustomerOrdersApiClient>(client => client.BaseAddress = new Uri("https+http://shop-api"));
builder.Services.AddHttpClient("shop-media", client => client.BaseAddress = new Uri("https+http://shop-api"));

// Za reverse proxy RemoteIpAddress to adres proxy – a to IP klienta przekazujemy do IdentityService (limity, dziennik zdarzeń)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
    {
        options.KnownProxies.Add(IPAddress.Parse(proxy));
    }
});

var app = builder.Build();

app.UseForwardedHeaders();
app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    ctx.Response.Headers["X-Frame-Options"] = "DENY";
    ctx.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    ctx.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        "script-src 'self' 'unsafe-inline'; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' data: https://fonts.gstatic.com; " +
        "img-src 'self' data: https: http:; " +
        "connect-src 'self' wss: ws:; " +
        "frame-ancestors 'none'; " +
        "base-uri 'self'; " +
        "form-action 'self'";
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
        : "~/";
    return TypedResults.LocalRedirect(safeReturn);
});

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
});

app.MapDefaultEndpoints();

app.Run();
