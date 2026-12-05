using MineOps.Domain.Entities;

namespace MineOps.Application.Services;

public enum ConflictResolution
{
    KeepLocal,
    KeepRemote
}

public sealed class SyncDashboardData
{
    public int PendingCount { get; set; }
    public int InProgressCount { get; set; }
    public int CompletedCount { get; set; }
    public int FailedCount { get; set; }
    public int ConflictCount { get; set; }
    public DateTime? LastSyncedAtUtc { get; set; }
    public bool IsOnline { get; set; }
    public IReadOnlyList<SyncQueueItem> RecentItems { get; set; } = Array.Empty<SyncQueueItem>();
}

public sealed class SyncResult
{
    public int Processed { get; set; }
    public int Failed { get; set; }
    public int Conflicts { get; set; }
    public int Skipped { get; set; }
    public List<string> Messages { get; set; } = new();
    public bool Offline { get; set; }
}

public interface ISyncEngine
{
    Task<SyncResult> SyncPendingAsync(CancellationToken cancellationToken = default);
    Task<SyncDashboardData> GetDashboardDataAsync(CancellationToken cancellationToken = default);
    Task<int> RetryFailedAsync(CancellationToken cancellationToken = default);
    Task<int> PurgeCompletedAsync(CancellationToken cancellationToken = default);
    Task<SyncResult> ResolveConflictAsync(Guid syncItemId, ConflictResolution resolution, CancellationToken cancellationToken = default);
}
