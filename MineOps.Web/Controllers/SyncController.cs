using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MineOps.Application.Services;

namespace MineOps.Web.Controllers;

[Authorize]
public sealed class SyncController : BaseController
{
    private readonly ISyncEngine _syncEngine;

    public SyncController(ISyncEngine syncEngine)
    {
        _syncEngine = syncEngine;
    }

    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        return View(await _syncEngine.GetDashboardDataAsync(cancellationToken));
    }

    [HttpPost]
    [Authorize(Policy = "OperatorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SyncNow(CancellationToken cancellationToken)
    {
        var result = await _syncEngine.SyncPendingAsync(cancellationToken);

        if (result.Offline)
        {
            NotifyError($"HQ is offline. {result.Skipped} item(s) are waiting in the local queue.");
        }
        else if (result.Failed > 0)
        {
            NotifyError($"{result.Processed} item(s) synced; {result.Failed} failed. Check the queue below.");
        }
        else if (result.Conflicts > 0)
        {
            NotifyError($"{result.Processed} item(s) synced; {result.Conflicts} conflict(s) need your decision below.");
        }
        else
        {
            NotifySuccess(result.Processed == 0
                ? "Everything is up to date. No items were waiting."
                : $"{result.Processed} item(s) synced to HQ successfully.");
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResolveConflict(Guid id, bool keepLocal, CancellationToken cancellationToken)
    {
        var result = await _syncEngine.ResolveConflictAsync(
            id,
            keepLocal ? ConflictResolution.KeepLocal : ConflictResolution.KeepRemote,
            cancellationToken);

        if (result.Processed > 0)
        {
            NotifySuccess(keepLocal
                ? "This device's change was pushed to HQ."
                : "The HQ version was kept and the local conflict was cleared.");
        }
        else
        {
            NotifyError(result.Messages.FirstOrDefault() ?? "The conflict could not be resolved.");
        }

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryFailed(CancellationToken cancellationToken)
    {
        var count = await _syncEngine.RetryFailedAsync(cancellationToken);
        NotifySuccess(count == 0 ? "There are no failed items to retry." : $"{count} failed item(s) were returned to the queue.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PurgeCompleted(CancellationToken cancellationToken)
    {
        var count = await _syncEngine.PurgeCompletedAsync(cancellationToken);
        NotifySuccess(count == 0 ? "There were no completed items to remove." : $"{count} completed item(s) were removed.");
        return RedirectToAction(nameof(Index));
    }
}
