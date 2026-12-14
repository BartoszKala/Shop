using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopService.Api.Extensions;
using ShopService.Application.Common;
using ShopService.Application.Contracts;
using ShopService.Application.Services;
using ShopService.Domain;

namespace ShopService.Api.Controllers;

[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Route("api/admin/discount-codes")]
[Produces("application/json")]
public sealed class AdminDiscountCodesController(DiscountCodeService discountCodeService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DiscountCodeResponse>>(StatusCodes.Status200OK)]
    public async Task<IReadOnlyList<DiscountCodeResponse>> GetAll(CancellationToken ct) =>
        await discountCodeService.GetAllAsync(ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<DiscountCodeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DiscountCodeResponse>> Get(DiscountCodeId id, CancellationToken ct) =>
        this.ToActionResult(await discountCodeService.GetAsync(id, ct));

    [HttpPost]
    [ProducesResponseType<DiscountCodeResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DiscountCodeResponse>> Create(DiscountCodeRequest request, CancellationToken ct) =>
        this.ToCreated(await discountCodeService.CreateAsync(request, ct), nameof(Get), d => new { id = d.Id });

    [HttpPut("{id:guid}")]
    [ProducesResponseType<DiscountCodeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DiscountCodeResponse>> Update(DiscountCodeId id, DiscountCodeRequest request, CancellationToken ct) =>
        this.ToActionResult(await discountCodeService.UpdateAsync(id, request, ct));

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Delete(DiscountCodeId id, CancellationToken ct) =>
        this.ToNoContent(await discountCodeService.DeleteAsync(id, ct));
}
