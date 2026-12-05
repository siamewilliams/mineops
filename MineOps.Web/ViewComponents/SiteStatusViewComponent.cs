using Microsoft.AspNetCore.Mvc;
using MineOps.Application.Services;

namespace MineOps.Web.ViewComponents;

public sealed class SiteStatusViewComponent : ViewComponent
{
    private readonly ISyncEngine _syncEngine;

    public SiteStatusViewComponent(ISyncEngine syncEngine)
    {
        _syncEngine = syncEngine;
    }

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var data = await _syncEngine.GetDashboardDataAsync();
        return View(new SiteStatusViewModel
        {
            PendingCount = data.PendingCount + data.FailedCount + data.ConflictCount,
            IsOnline = data.IsOnline
        });
    }
}

public sealed class SiteStatusViewModel
{
    public int PendingCount { get; init; }
    public bool IsOnline { get; init; }
}
