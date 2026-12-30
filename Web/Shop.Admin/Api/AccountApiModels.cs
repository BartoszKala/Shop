using System.ComponentModel.DataAnnotations;

namespace Shop.Admin.Api;

public sealed record UserProfileDto(
    Guid Id,
    string Email,
    bool EmailConfirmed,
    string? FirstName,
    string? LastName,
    bool TwoFactorEnabled,
    IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt,
    bool MarketingConsent,
    bool RequiresTermsAcceptance);

public sealed record TwoFactorStatusDto(bool IsEnabled, int RecoveryCodesLeft);

public sealed record AuthenticatorSetupDto(string SharedKey, string AuthenticatorUri, string QrCodeImage);

public sealed record RecoveryCodesDto(IReadOnlyList<string> RecoveryCodes);

public sealed record MessageDto(string Message);

public sealed record SessionDto(
    Guid Id,
    DateTimeOffset StartedAt,
    DateTimeOffset LastActiveAt,
    string? IpAddress,
    string? UserAgent,
    bool IsCurrent);

public sealed record SecurityEventDto(
    Guid Id,
    string Type,
    DateTimeOffset OccurredAt,
    string? IpAddress,
    string? UserAgent,
    string? Details,
    bool PerformedByAnotherUser);

public sealed class ProfileForm
{
    [MaxLength(100, ErrorMessage = "Imię może mieć najwyżej 100 znaków.")]
    public string? FirstName { get; set; }

    [MaxLength(100, ErrorMessage = "Nazwisko może mieć najwyżej 100 znaków.")]
    public string? LastName { get; set; }

    public static ProfileForm From(UserProfileDto profile) => new()
    {
        FirstName = profile.FirstName,
        LastName = profile.LastName
    };
}

public sealed class ChangePasswordForm
{
    [Required(ErrorMessage = "Obecne hasło jest wymagane.")]
    [MaxLength(128)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nowe hasło jest wymagane.")]
    [MinLength(8, ErrorMessage = "Hasło musi mieć co najmniej 8 znaków.")]
    [MaxLength(128)]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Powtórz nowe hasło.")]
    [Compare(nameof(NewPassword), ErrorMessage = "Hasła nie są identyczne.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class ChangeEmailForm
{
    [Required(ErrorMessage = "Nowy adres e-mail jest wymagany.")]
    [EmailAddress(ErrorMessage = "Nieprawidłowy adres e-mail.")]
    [MaxLength(256)]
    public string NewEmail { get; set; } = string.Empty;

    [Required(ErrorMessage = "Obecne hasło jest wymagane.")]
    [MaxLength(128)]
    public string Password { get; set; } = string.Empty;
}

public sealed class EnableTwoFactorForm
{
    [Required(ErrorMessage = "Kod jest wymagany.")]
    [RegularExpression(@"^[0-9\s-]{6,9}$", ErrorMessage = "Kod musi składać się z 6 cyfr.")]
    public string Code { get; set; } = string.Empty;
}

public sealed class ConfirmPasswordForm
{
    [Required(ErrorMessage = "Hasło jest wymagane.")]
    [MaxLength(128)]
    public string Password { get; set; } = string.Empty;
}

public sealed record ConsentEntryDto(string Type, bool Granted, string? DocumentVersion, DateTimeOffset RecordedAt);

public sealed record ConsentsDto(
    bool MarketingConsent,
    string? AcceptedTermsVersion,
    string? AcceptedPrivacyPolicyVersion,
    string CurrentTermsVersion,
    string CurrentPrivacyPolicyVersion,
    IReadOnlyList<ConsentEntryDto> History);
