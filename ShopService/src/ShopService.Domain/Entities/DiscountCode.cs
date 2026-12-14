using System.Security.Cryptography;
using ShopService.Domain.Common;

namespace ShopService.Domain.Entities;

public enum DiscountValueType
{
    Percentage,
    FixedAmount
}

/// <summary>
/// Jednorazowy lub wielokrotny kod rabatowy (np. kupon papierowy dołączany do zamówienia dla konkretnego klienta).
/// </summary>
public class DiscountCode
{
    public const int CodeMaxLength = 50;
    public const int EmailMaxLength = 256;
    public const int NoteMaxLength = 200;
    public const int MinPercent = 1;
    public const int MaxPercent = 99;
    public const decimal MaxFixedAmount = 1_000_000m;

    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private DiscountCode()
    {
    }

    public DiscountCodeId Id { get; private set; }
    public string Code { get; private set; } = string.Empty;
    public DiscountValueType DiscountType { get; private set; }
    public decimal DiscountValue { get; private set; }
    public int? MaxUses { get; private set; }
    public int UsedCount { get; private set; }
    public string? AssignedEmail { get; private set; }
    public DateTimeOffset? StartsAt { get; private set; }
    public DateTimeOffset? EndsAt { get; private set; }
    public bool IsActive { get; private set; } = true;
    public string? Note { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint Version { get; private set; }

    public static string GenerateRandomCode(string prefix = "VIP") =>
        $"{prefix}-{RandomNumberGenerator.GetString(CodeAlphabet, 8)}";

    public static Result<DiscountCode> Create(
        string code,
        DiscountValueType discountType,
        decimal discountValue,
        int? maxUses,
        string? assignedEmail,
        DateTimeOffset? startsAt,
        DateTimeOffset? endsAt,
        bool isActive,
        string? note,
        DateTimeOffset now)
    {
        var entity = new DiscountCode
        {
            Id = DiscountCodeId.New(),
            CreatedAt = now
        };

        var result = entity.Update(code, discountType, discountValue, maxUses, assignedEmail, startsAt, endsAt, isActive, note, now);
        return result.IsSuccess ? entity : result.Error;
    }

    public Result Update(
        string code,
        DiscountValueType discountType,
        decimal discountValue,
        int? maxUses,
        string? assignedEmail,
        DateTimeOffset? startsAt,
        DateTimeOffset? endsAt,
        bool isActive,
        string? note,
        DateTimeOffset now)
    {
        var normalizedCode = string.IsNullOrWhiteSpace(code) ? string.Empty : code.Trim().ToUpperInvariant();
        if (normalizedCode.Length is < 3 or > CodeMaxLength || !normalizedCode.All(IsValidCodeChar))
        {
            return Error.Validation(nameof(Code),
                $"Kod rabatowy musi mieć od 3 do {CodeMaxLength} znaków (litery A–Z, cyfry, '-' lub '_').");
        }

        if (discountType == DiscountValueType.Percentage)
        {
            if (discountValue is < MinPercent or > MaxPercent || decimal.Truncate(discountValue) != discountValue)
            {
                return Error.Validation(nameof(DiscountValue),
                    $"Rabat procentowy musi być liczbą całkowitą z zakresu {MinPercent}–{MaxPercent}%.");
            }
        }
        else if (discountType == DiscountValueType.FixedAmount)
        {
            if (discountValue is <= 0 or > MaxFixedAmount || decimal.Round(discountValue, 2) != discountValue)
            {
                return Error.Validation(nameof(DiscountValue),
                    "Rabat kwotowy musi mieścić się w zakresie 0,01–1 000 000 zł (maks. 2 miejsca po przecinku).");
            }
        }
        else
        {
            return Error.Validation(nameof(DiscountType), "Nieprawidłowy rodzaj rabatu.");
        }

        if (maxUses is < 1)
        {
            return Error.Validation(nameof(MaxUses), "Limit użyć musi wynosić co najmniej 1 (lub zostać pusty dla braku limitu).");
        }
        if (maxUses.HasValue && maxUses.Value < UsedCount)
        {
            return Error.Validation(nameof(MaxUses), $"Limit użyć nie może być mniejszy niż dotychczasowe użycia ({UsedCount}).");
        }

        var normalizedEmail = string.IsNullOrWhiteSpace(assignedEmail) ? null : assignedEmail.Trim();
        if (normalizedEmail is { Length: > EmailMaxLength })
        {
            return Error.Validation(nameof(AssignedEmail), $"Adres e-mail może mieć najwyżej {EmailMaxLength} znaków.");
        }

        startsAt = startsAt?.ToUniversalTime();
        endsAt = endsAt?.ToUniversalTime();
        if (startsAt.HasValue && endsAt.HasValue && endsAt.Value <= startsAt.Value)
        {
            return Error.Validation(nameof(EndsAt), "Data zakończenia ważności musi być późniejsza niż data rozpoczęcia.");
        }

        var normalizedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (normalizedNote is { Length: > NoteMaxLength })
        {
            return Error.Validation(nameof(Note), $"Notatka może mieć najwyżej {NoteMaxLength} znaków.");
        }

        Code = normalizedCode;
        DiscountType = discountType;
        DiscountValue = discountValue;
        MaxUses = maxUses;
        AssignedEmail = normalizedEmail;
        StartsAt = startsAt;
        EndsAt = endsAt;
        IsActive = isActive;
        Note = normalizedNote;
        UpdatedAt = now;
        return Result.Success();
    }

    public Result CanRedeem(string customerEmail, DateTimeOffset now)
    {
        if (!IsActive)
        {
            return Error.Validation("PromoCode", $"Kod rabatowy „{Code}” jest nieaktywny.");
        }
        if (MaxUses.HasValue && UsedCount >= MaxUses.Value)
        {
            return Error.Validation("PromoCode", $"Kod rabatowy „{Code}” został już wykorzystany.");
        }
        if (StartsAt.HasValue && now < StartsAt.Value)
        {
            return Error.Validation("PromoCode", $"Kod rabatowy „{Code}” nie jest jeszcze aktywny.");
        }
        if (EndsAt.HasValue && now > EndsAt.Value)
        {
            return Error.Validation("PromoCode", $"Kod rabatowy „{Code}” wygasł.");
        }
        if (!string.IsNullOrWhiteSpace(AssignedEmail)
            && !string.Equals(AssignedEmail, customerEmail.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            return Error.Validation("PromoCode", $"Kod rabatowy „{Code}” jest przypisany do innego klienta.");
        }

        return Result.Success();
    }

    public Money CalculateDiscount(Money baseAmount)
    {
        if (baseAmount == Money.Zero)
        {
            return Money.Zero;
        }

        var raw = DiscountType == DiscountValueType.Percentage
            ? decimal.Round(baseAmount.Amount * DiscountValue / 100m, 2, MidpointRounding.AwayFromZero)
            : DiscountValue;

        return Money.From(Math.Min(baseAmount.Amount, Math.Max(0m, raw)));
    }

    public Result Redeem(string customerEmail, DateTimeOffset now)
    {
        var check = CanRedeem(customerEmail, now);
        if (!check.IsSuccess)
        {
            return check;
        }

        UsedCount++;
        UpdatedAt = now;
        return Result.Success();
    }

    private static bool IsValidCodeChar(char c) =>
        c is (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '-' or '_';
}
