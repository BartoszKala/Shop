using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Shop.Admin.Auth;

/// <summary>Nazwy claimów i ról z tokenu IdentityService.</summary>
public static class ShopClaims
{
    public const string Subject = "sub";
    public const string SessionId = "sid";
    public const string Email = "email";
    public const string Name = "name";
    public const string Role = "role";

    public const string AdminRole = "Admin";

    private static readonly string[] CopiedClaims = [Subject, SessionId, Email, Name, Role];

    /// <summary>Tożsamość do cookie Shop.Admin zbudowana z claimów access tokenu (token przyszedł bezpośrednio z IdentityService).</summary>
    public static ClaimsPrincipal CreatePrincipal(string accessToken)
    {
        var token = new JsonWebToken(accessToken);
        var claims = token.Claims.Where(c => CopiedClaims.Contains(c.Type)).Select(c => new Claim(c.Type, c.Value));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme, Name, Role));
    }
}
