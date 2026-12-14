using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Shop.Web.Api;
using Shop.Web.Auth;
using Shop.Web.Components;
using Shop.Web.Components.Shared;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Shop.Web loguje się w IdentityService po stronie serwera; przeglądarka dostaje tylko cookie (tokeny zostają w TokenStore)
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "shop.auth";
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

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TokenStore>();
builder.Services.AddScoped<AccessTokenProvider>();
builder.Services.AddScoped<AdminFilterStateStore>();
builder.Services.AddHttpClient<IdentityApiClient>(client => client.BaseAddress = new Uri("https+http://identity-api"));
builder.Services.AddHttpClient<AccountApiClient>(client => client.BaseAddress = new Uri("https+http://identity-api"));
builder.Services.AddHttpClient<ShopApiClient>(client => client.BaseAddress = new Uri("https+http://shop-api"));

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
    return TypedResults.LocalRedirect(string.IsNullOrEmpty(returnUrl) ? "~/" : $"~/{returnUrl.TrimStart('/')}");
});

app.MapDefaultEndpoints();

app.Run();
