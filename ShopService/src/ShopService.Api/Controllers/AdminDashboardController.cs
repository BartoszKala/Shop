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
}
