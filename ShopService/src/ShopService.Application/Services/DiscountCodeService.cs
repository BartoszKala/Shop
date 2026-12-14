using ShopService.Application.Abstractions;
using ShopService.Application.Common;
using ShopService.Application.Contracts;
using ShopService.Domain;
using ShopService.Domain.Common;
using ShopService.Domain.Entities;

namespace ShopService.Application.Services;

public sealed class DiscountCodeService(
    IDiscountCodeRepository discountCodes,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public Task<IReadOnlyList<DiscountCodeResponse>> GetAllAsync(CancellationToken ct) =>
        discountCodes.GetAllAsync(ct);

    public async Task<Result<DiscountCodeResponse>> GetAsync(DiscountCodeId id, CancellationToken ct) =>
        await discountCodes.GetAsync(id, ct) is { } code ? code : DiscountCodeErrors.NotFound;

    public async Task<Result<DiscountCodeResponse>> CreateAsync(DiscountCodeRequest request, CancellationToken ct)
    {
        var code = string.IsNullOrWhiteSpace(request.Code)
            ? DiscountCode.GenerateRandomCode()
            : request.Code.Trim().ToUpperInvariant();

        if (await discountCodes.CodeExistsAsync(code, exceptId: null, ct))
        {
            return DiscountCodeErrors.CodeTaken;
        }

        var created = DiscountCode.Create(
            code,
            request.DiscountType,
            request.DiscountValue,
            request.MaxUses,
            request.AssignedEmail,
            request.StartsAt,
            request.EndsAt,
            request.IsActive,
            request.Note,
            timeProvider.GetUtcNow());

        if (!created.IsSuccess)
        {
            return created.Error;
        }

        discountCodes.Add(created.Value);
        var saved = await unitOfWork.SaveChangesAsync(ct);
        if (!saved.IsSuccess)
        {
            return saved.Error;
        }

        return DiscountCodeResponse.From(created.Value);
    }

    public async Task<Result<DiscountCodeResponse>> UpdateAsync(DiscountCodeId id, DiscountCodeRequest request, CancellationToken ct)
    {
        var entity = await discountCodes.FindAsync(id, ct);
        if (entity is null)
        {
            return DiscountCodeErrors.NotFound;
        }

        var code = string.IsNullOrWhiteSpace(request.Code)
            ? entity.Code
            : request.Code.Trim().ToUpperInvariant();

        if (await discountCodes.CodeExistsAsync(code, exceptId: id, ct))
        {
            return DiscountCodeErrors.CodeTaken;
        }

        var updated = entity.Update(
            code,
            request.DiscountType,
            request.DiscountValue,
            request.MaxUses,
            request.AssignedEmail,
            request.StartsAt,
            request.EndsAt,
            request.IsActive,
            request.Note,
            timeProvider.GetUtcNow());

        if (!updated.IsSuccess)
        {
            return updated.Error;
        }

        var saved = await unitOfWork.SaveChangesAsync(ct);
        if (!saved.IsSuccess)
        {
            return saved.Error;
        }

        return DiscountCodeResponse.From(entity);
    }

    public async Task<Result> DeleteAsync(DiscountCodeId id, CancellationToken ct)
    {
        var entity = await discountCodes.FindAsync(id, ct);
        if (entity is null)
        {
            return DiscountCodeErrors.NotFound;
        }

        discountCodes.Remove(entity);
        return await unitOfWork.SaveChangesAsync(ct);
    }
}
