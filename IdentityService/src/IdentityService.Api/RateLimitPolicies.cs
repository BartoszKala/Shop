using System.ComponentModel.DataAnnotations;

namespace IdentityService.Api;

public static class RateLimitPolicies
{
    /// <summary>Logowanie, rejestracja, reset hasła – ochrona przed zgadywaniem haseł (partycja po IP klienta).</summary>
    public const string Auth = "auth";

    /// <summary>
    /// Odświeżanie i unieważnianie tokenów. Osobny, łagodniejszy limit: każda aktywna sesja odświeża token co kilkanaście
    /// minut, a za jednym adresem (NAT, biuro) bywa wielu użytkowników. Refresh tokenu (256 bitów) nie da się zgadnąć,
    /// więc ten limit chroni tylko przed zalewem żądań.
    /// </summary>
    public const string Token = "token";
}

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    [Range(1, 100_000)]
    public int AuthPermitLimit { get; set; } = 10;

    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan AuthWindow { get; set; } = TimeSpan.FromMinutes(1);

    [Range(1, 100_000)]
    public int TokenPermitLimit { get; set; } = 60;

    [Range(typeof(TimeSpan), "00:00:01", "01:00:00")]
    public TimeSpan TokenWindow { get; set; } = TimeSpan.FromMinutes(1);
}
