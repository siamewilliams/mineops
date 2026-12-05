using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MineOps.Application.Services;
using MineOps.Web.Models;

namespace MineOps.Web.Controllers;

[Authorize]
public sealed class HomeController : BaseController
{
    private readonly IDashboardService _dashboardService;

    public HomeController(IDashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        return View(await _dashboardService.GetDashboardDataAsync(cancellationToken));
    }

    [AllowAnonymous]
    public IActionResult Error(int? statusCode = null)
    {
        return View(new ErrorViewModel
        {
            RequestId = HttpContext.TraceIdentifier,
            StatusCode = statusCode ?? Response.StatusCode
        });
    }
}
