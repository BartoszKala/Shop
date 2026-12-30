using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopService.Application.Abstractions;
using ShopService.Application.Common;
using ShopService.Application.Contracts;

namespace ShopService.Api.Controllers;

[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Route("api/admin/dashboard")]
[Produces("application/json")]
public sealed class AdminDashboardController(IDashboardQueries dashboard) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<AdminDashboardResponse>(StatusCodes.Status200OK)]
    public async Task<AdminDashboardResponse> Get(CancellationToken ct) =>
        await dashboard.GetAdminDashboardAsync(ct);

    [HttpGet("trends")]
    [ProducesResponseType<ProductTrendsResponse>(StatusCodes.Status200OK)]
    public async Task<ProductTrendsResponse> GetTrends(
        [FromQuery] int? year,
        [FromQuery] bool allYears = false,
        [FromQuery] Guid? categoryId = null,
        [FromQuery] Guid[]? productIds = null,
        [FromQuery] int leadTimeDays = 21,
        CancellationToken ct = default)
    {
        var request = new ProductTrendsRequest(
            year,
            allYears,
            categoryId is { } cid ? ShopService.Domain.CategoryId.From(cid) : null,
            (productIds ?? []).Select(ShopService.Domain.ProductId.From).ToList(),
            leadTimeDays);

        return await dashboard.GetProductTrendsAsync(request, ct);
    }
}
