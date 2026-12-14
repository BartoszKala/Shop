using System.ComponentModel.DataAnnotations;
using ShopService.Domain;
using ShopService.Domain.Entities;

namespace ShopService.Application.Contracts;

public sealed record DiscountCodeRequest
{
    [MaxLength(DiscountCode.CodeMaxLength)]
    public string? Code { get; init; }

    public DiscountValueType DiscountType { get; init; } = DiscountValueType.Percentage;

    [Range(typeof(decimal), "0.01", "1000000", ParseLimitsInInvariantCulture = true)]
    public decimal DiscountValue { get; init; }

    [Range(1, 1_000_000)]
    public int? MaxUses { get; init; }

    [EmailAddress, MaxLength(DiscountCode.EmailMaxLength)]
    public string? AssignedEmail { get; init; }

    public DateTimeOffset? StartsAt { get; init; }

    public DateTimeOffset? EndsAt { get; init; }

    public bool IsActive { get; init; } = true;

    [MaxLength(DiscountCode.NoteMaxLength)]
    public string? Note { get; init; }
}

public sealed record DiscountCodeResponse(
    DiscountCodeId Id,
    string Code,
    DiscountValueType DiscountType,
    decimal DiscountValue,
    int? MaxUses,
    int UsedCount,
    string? AssignedEmail,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    bool IsActive,
    string? Note,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static DiscountCodeResponse From(DiscountCode entity) => new(
        entity.Id,
        entity.Code,
        entity.DiscountType,
        entity.DiscountValue,
        entity.MaxUses,
        entity.UsedCount,
        entity.AssignedEmail,
        entity.StartsAt,
        entity.EndsAt,
        entity.IsActive,
        entity.Note,
        entity.CreatedAt,
        entity.UpdatedAt);
}
