using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MineOps.Application.Common;
using MineOps.Application.Services;
using MineOps.Domain.Constants;
using MineOps.Domain.Entities;
using MineOps.Domain.Enums;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Infrastructure.Services;

public sealed class SyncEngine : ISyncEngine
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly LocalDbContext _local;
    private readonly RemoteDbContext _remote;
    private readonly IConnectivityService _connectivity;
    private readonly IDataOperationSuppressor _suppressor;
    private readonly ILogger<SyncEngine> _logger;
    private readonly int _batchSize;
    private readonly int _maxAttempts;
    private readonly bool _pullIdentity;

    public SyncEngine(
        LocalDbContext local,
        RemoteDbContext remote,
        IConnectivityService connectivity,
        IDataOperationSuppressor suppressor,
        ILogger<SyncEngine> logger,
        IConfiguration configuration)
    {
        _local = local;
        _remote = remote;
        _connectivity = connectivity;
        _suppressor = suppressor;
        _logger = logger;
        _batchSize = configuration.GetValue("Sync:BatchSize", 50);
        _maxAttempts = configuration.GetValue("Sync:MaxAttempts", 5);
        _pullIdentity = configuration.GetValue("Sync:PullIdentity", true);
    }

    public async Task<SyncResult> SyncPendingAsync(CancellationToken cancellationToken = default)
    {
        var result = new SyncResult();
        var now = DateTime.UtcNow;

        if (!await _connectivity.IsOnlineAsync(cancellationToken))
        {
            result.Offline = true;
            result.Skipped = await EligibleQuery(now).CountAsync(cancellationToken);
            _logger.LogInformation("Sync skipped: HQ connectivity unavailable. {Pending} item(s) waiting.", result.Skipped);
            return result;
        }

        var items = await EligibleQuery(now)
            .AsNoTracking()
            .OrderBy(x => x.CreatedAtUtc)
            .Take(Math.Max(1, _batchSize))
            .ToListAsync(cancellationToken);

        foreach (var item in items)
        {
            await MarkInProgressAsync(item.Id, cancellationToken);

            try
            {
                await ApplyAsync(item, force: false, cancellationToken);
                await CompleteAsync(item.Id, cancellationToken);
                result.Processed++;
            }
            catch (Exception exception) when (exception is SyncConflictException or DbUpdateConcurrencyException)
            {
                var error = Truncate(exception.Message, 4000);

                await _local.SyncQueue
                    .Where(x => x.Id == item.Id)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.Status, SyncStatus.Conflict)
                            .SetProperty(x => x.NextRetryAtUtc, (DateTime?)null)
                            .SetProperty(x => x.Error, error),
                        cancellationToken);

                result.Conflicts++;
                result.Messages.Add($"{item.EntityType}/{item.EntityId}: {error}");
                _logger.LogWarning("Sync conflict for {EntityType} {EntityId}: {Error}", item.EntityType, item.EntityId, error);
            }
            catch (Exception exception)
            {
                var attempts = item.Attempts + 1;
                var delayMinutes = Math.Min(60, Math.Pow(2, attempts));
                var nextRetry = DateTime.UtcNow.AddMinutes(delayMinutes);
                var error = Truncate(exception.Message, 4000);

                await _local.SyncQueue
                    .Where(x => x.Id == item.Id)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(x => x.Status, attempts >= _maxAttempts ? SyncStatus.Failed : SyncStatus.Pending)
                            .SetProperty(x => x.Attempts, attempts)
                            .SetProperty(x => x.NextRetryAtUtc, attempts >= _maxAttempts ? (DateTime?)null : nextRetry)
                            .SetProperty(x => x.Error, error),
                        cancellationToken);

                result.Failed++;
                result.Messages.Add($"{item.EntityType}/{item.EntityId}: {error}");
                _logger.LogWarning(exception, "Sync failed for {EntityType} {EntityId}. Attempt {Attempts}.", item.EntityType, item.EntityId, attempts);
            }
        }

        if (_pullIdentity)
        {
            try
            {
                await PullIdentityAsync(cancellationToken);
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Could not pull identity data from HQ.");
            }
        }

        if (items.Count > 0)
        {
            _logger.LogInformation(
                "Sync complete. {Processed} processed, {Failed} failed, {Conflicts} conflict(s).",
                result.Processed, result.Failed, result.Conflicts);
        }

        return result;
    }

    public async Task<SyncDashboardData> GetDashboardDataAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var pendingCount = await _local.SyncQueue.CountAsync(x => x.Status == SyncStatus.Pending, cancellationToken);
        var inProgressCount = await _local.SyncQueue.CountAsync(x => x.Status == SyncStatus.InProgress, cancellationToken);
        var completedCount = await _local.SyncQueue.CountAsync(x => x.Status == SyncStatus.Completed, cancellationToken);
        var failedCount = await _local.SyncQueue.CountAsync(x => x.Status == SyncStatus.Failed, cancellationToken);
        var conflictCount = await _local.SyncQueue.CountAsync(x => x.Status == SyncStatus.Conflict, cancellationToken);

        var lastCompleted = await _local.SyncQueue
            .Where(x => x.Status == SyncStatus.Completed && x.CompletedAtUtc != null)
            .OrderByDescending(x => x.CompletedAtUtc)
            .Select(x => x.CompletedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

        var recent = await _local.SyncQueue
            .AsNoTracking()
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(12)
            .ToListAsync(cancellationToken);

        return new SyncDashboardData
        {
            PendingCount = pendingCount,
            InProgressCount = inProgressCount,
            CompletedCount = completedCount,
            FailedCount = failedCount,
            ConflictCount = conflictCount,
            LastSyncedAtUtc = lastCompleted,
            IsOnline = await _connectivity.IsOnlineAsync(cancellationToken),
            RecentItems = recent
        };
    }

    public async Task<int> RetryFailedAsync(CancellationToken cancellationToken = default)
    {
        var failedCount = await _local.SyncQueue.CountAsync(x => x.Status == SyncStatus.Failed, cancellationToken);
        if (failedCount == 0)
        {
            return 0;
        }

        await _local.SyncQueue
            .Where(x => x.Status == SyncStatus.Failed)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, SyncStatus.Pending)
                    .SetProperty(x => x.Attempts, 0)
                    .SetProperty(x => x.NextRetryAtUtc, (DateTime?)null)
                    .SetProperty(x => x.Error, (string?)null),
                cancellationToken);

        return failedCount;
    }

    public async Task<int> PurgeCompletedAsync(CancellationToken cancellationToken = default)
    {
        return await _local.SyncQueue
            .Where(x => x.Status == SyncStatus.Completed)
            .ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<SyncResult> ResolveConflictAsync(
        Guid syncItemId,
        ConflictResolution resolution,
        CancellationToken cancellationToken = default)
    {
        var result = new SyncResult();

        var item = await _local.SyncQueue
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == syncItemId, cancellationToken);

        if (item is null)
        {
            result.Messages.Add("The sync item could not be found.");
            return result;
        }

        if (item.Status != SyncStatus.Conflict)
        {
            result.Messages.Add("The sync item is not in conflict.");
            return result;
        }

        if (resolution == ConflictResolution.KeepRemote)
        {
            await ApplyRemoteToLocalAsync(item, cancellationToken);

            await _local.SyncQueue
                .Where(x => x.Id == syncItemId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status, SyncStatus.Completed)
                        .SetProperty(x => x.CompletedAtUtc, DateTime.UtcNow)
                        .SetProperty(x => x.Error, (string?)"Resolved: kept the HQ version."),
                    cancellationToken);

            result.Processed++;
            return result;
        }

        try
        {
            await ApplyAsync(item, force: true, cancellationToken);
            await CompleteAsync(item.Id, cancellationToken);
            result.Processed++;
        }
        catch (Exception exception)
        {
            var error = Truncate(exception.Message, 4000);

            await _local.SyncQueue
                .Where(x => x.Id == syncItemId)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status, SyncStatus.Conflict)
                        .SetProperty(x => x.NextRetryAtUtc, (DateTime?)null)
                        .SetProperty(x => x.Error, error),
                    cancellationToken);

            result.Failed++;
            result.Messages.Add(error);
            _logger.LogWarning(exception, "Conflict resolution failed for {EntityType} {EntityId}.", item.EntityType, item.EntityId);
        }

        return result;
    }

    private IQueryable<SyncQueueItem> EligibleQuery(DateTime now)
    {
        return _local.SyncQueue.Where(x =>
            x.Status == SyncStatus.Pending ||
            (x.Status == SyncStatus.InProgress && x.CreatedAtUtc <= now.AddMinutes(-10)) ||
            (x.Status == SyncStatus.Failed && x.Attempts < _maxAttempts &&
             (x.NextRetryAtUtc == null || x.NextRetryAtUtc <= now)));
    }

    private async Task MarkInProgressAsync(Guid id, CancellationToken cancellationToken)
    {
        await _local.SyncQueue
            .Where(x => x.Id == id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, SyncStatus.InProgress)
                    .SetProperty(x => x.Error, (string?)null),
                cancellationToken);
    }

    private async Task CompleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await _local.SyncQueue
            .Where(x => x.Id == id)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(x => x.Status, SyncStatus.Completed)
                    .SetProperty(x => x.CompletedAtUtc, DateTime.UtcNow)
                    .SetProperty(x => x.Error, (string?)null),
                cancellationToken);
    }

    private async Task ApplyAsync(SyncQueueItem item, bool force, CancellationToken cancellationToken)
    {
        var baseRowVersion = ReadBaseRowVersion(item.Payload);

        switch (item.EntityType)
        {
            case SyncEntityTypes.Equipment:
                await UpsertAsync(Deserialize<Equipment>(item.Payload), item.Operation, baseRowVersion, force, cancellationToken);
                break;
            case SyncEntityTypes.Employee:
                await UpsertAsync(Deserialize<Employee>(item.Payload), item.Operation, baseRowVersion, force, cancellationToken);
                break;
            case SyncEntityTypes.ProductionRecord:
                await UpsertAsync(Deserialize<ProductionRecord>(item.Payload), item.Operation, baseRowVersion, force, cancellationToken);
                break;
            case SyncEntityTypes.Incident:
                await UpsertAsync(Deserialize<Incident>(item.Payload), item.Operation, baseRowVersion, force, cancellationToken);
                break;
            case SyncEntityTypes.MaintenanceLog:
                await UpsertAsync(Deserialize<MaintenanceLog>(item.Payload), item.Operation, baseRowVersion, force, cancellationToken);
                break;
            case SyncEntityTypes.ApplicationUser:
                await UpsertUserAsync(Deserialize<ApplicationUser>(item.Payload), item.Operation, cancellationToken);
                break;
            case SyncEntityTypes.IdentityRole:
                await UpsertRoleAsync(Deserialize<IdentityRole<Guid>>(item.Payload), item.Operation, cancellationToken);
                break;
            case SyncEntityTypes.IdentityUserRole:
                await ApplyUserRoleAsync(Deserialize<IdentityUserRole<Guid>>(item.Payload), item.Operation, cancellationToken);
                break;
            default:
                throw new InvalidOperationException($"Unsupported sync entity type '{item.EntityType}'.");
        }
    }

    private static T Deserialize<T>(string payload)
    {
        return JsonSerializer.Deserialize<T>(payload, JsonOptions)
               ?? throw new InvalidOperationException($"Unable to deserialize {typeof(T).Name} payload.");
    }

    private async Task UpsertAsync<T>(
        T entity,
        SyncOperation operation,
        byte[]? baseRowVersion,
        bool force,
        CancellationToken cancellationToken)
        where T : BaseEntity
    {
        var existing = await _remote.Set<T>()
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(x => x.Id == entity.Id, cancellationToken);

        if (existing is null)
        {
            if (operation != SyncOperation.Delete)
            {
                _remote.Set<T>().Add(entity);
                await _remote.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        if (!force &&
            operation != SyncOperation.Create &&
            baseRowVersion is { Length: > 0 } &&
            !baseRowVersion.AsSpan().SequenceEqual(existing.RowVersion))
        {
            throw new SyncConflictException(
                $"Conflict detected for {typeof(T).Name} {entity.Id}. " +
                "The record was changed at HQ after this device started editing it, so the local change was not applied.");
        }

        if (operation == SyncOperation.Delete)
        {
            existing.IsDeleted = true;
            existing.DeletedAtUtc = entity.DeletedAtUtc ?? DateTime.UtcNow;
            existing.DeletedBy = entity.DeletedBy ?? "sync";
            existing.RowVersion = entity.RowVersion;
        }
        else
        {
            _remote.Entry(existing).CurrentValues.SetValues(entity);
            _remote.Entry(existing).State = EntityState.Modified;
        }

        await _remote.SaveChangesAsync(cancellationToken);
    }

    private async Task UpsertUserAsync(ApplicationUser user, SyncOperation operation, CancellationToken cancellationToken)
    {
        var existing = await _remote.Users
            .FirstOrDefaultAsync(x => x.Id == user.Id, cancellationToken);

        if (operation == SyncOperation.Delete)
        {
            if (existing is not null)
            {
                _remote.Users.Remove(existing);
                await _remote.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        if (existing is null)
        {
            _remote.Users.Add(user);
        }
        else
        {
            _remote.Entry(existing).CurrentValues.SetValues(user);
            _remote.Entry(existing).State = EntityState.Modified;
        }

        await _remote.SaveChangesAsync(cancellationToken);
    }

    private async Task UpsertRoleAsync(IdentityRole<Guid> role, SyncOperation operation, CancellationToken cancellationToken)
    {
        var existing = await _remote.Roles
            .FirstOrDefaultAsync(x => x.Id == role.Id, cancellationToken);

        if (operation == SyncOperation.Delete)
        {
            if (existing is not null)
            {
                _remote.Roles.Remove(existing);
                await _remote.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        if (existing is null)
        {
            _remote.Roles.Add(role);
        }
        else
        {
            _remote.Entry(existing).CurrentValues.SetValues(role);
            _remote.Entry(existing).State = EntityState.Modified;
        }

        await _remote.SaveChangesAsync(cancellationToken);
    }

    private async Task ApplyUserRoleAsync(IdentityUserRole<Guid> userRole, SyncOperation operation, CancellationToken cancellationToken)
    {
        var existing = await _remote.UserRoles
            .FirstOrDefaultAsync(x => x.UserId == userRole.UserId && x.RoleId == userRole.RoleId, cancellationToken);

        if (operation == SyncOperation.Delete)
        {
            if (existing is not null)
            {
                _remote.UserRoles.Remove(existing);
                await _remote.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        if (existing is null)
        {
            _remote.UserRoles.Add(userRole);
            await _remote.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task PullIdentityAsync(CancellationToken cancellationToken)
    {
        var pendingUserIds = await _local.SyncQueue
            .AsNoTracking()
            .Where(x => x.Status != SyncStatus.Completed &&
                        (x.EntityType == SyncEntityTypes.ApplicationUser ||
                         x.EntityType == SyncEntityTypes.IdentityUserRole))
            .Select(x => x.EntityId)
            .ToListAsync(cancellationToken);

        var pendingRoleIds = await _local.SyncQueue
            .AsNoTracking()
            .Where(x => x.Status != SyncStatus.Completed && x.EntityType == SyncEntityTypes.IdentityRole)
            .Select(x => x.EntityId)
            .ToListAsync(cancellationToken);

        var skipUsers = pendingUserIds.ToHashSet();
        var skipRoles = pendingRoleIds.ToHashSet();

        var remoteRoles = await _remote.Roles.AsNoTracking().ToListAsync(cancellationToken);
        var remoteUsers = await _remote.Users.AsNoTracking().ToListAsync(cancellationToken);
        var remoteLinks = await _remote.UserRoles
            .AsNoTracking()
            .Select(x => new { x.UserId, x.RoleId })
            .ToListAsync(cancellationToken);

        using (_suppressor.Suppress())
        {
            var localRoles = await _local.Roles.ToDictionaryAsync(x => x.Id, cancellationToken);
            foreach (var role in remoteRoles)
            {
                if (skipRoles.Contains(role.Id))
                {
                    continue;
                }

                if (localRoles.TryGetValue(role.Id, out var existing))
                {
                    _local.Entry(existing).CurrentValues.SetValues(role);
                }
                else
                {
                    _local.Roles.Add(role);
                }
            }

            await _local.SaveChangesAsync(cancellationToken);

            var localUsers = await _local.Users.ToDictionaryAsync(x => x.Id, cancellationToken);
            foreach (var user in remoteUsers)
            {
                if (skipUsers.Contains(user.Id))
                {
                    continue;
                }

                if (localUsers.TryGetValue(user.Id, out var existing))
                {
                    _local.Entry(existing).CurrentValues.SetValues(user);
                }
                else
                {
                    _local.Users.Add(user);
                }
            }

            await _local.SaveChangesAsync(cancellationToken);

            var localLinks = await _local.UserRoles
                .Select(x => new { x.UserId, x.RoleId })
                .ToListAsync(cancellationToken);
            var localKeys = localLinks.Select(x => (x.UserId, x.RoleId)).ToHashSet();

            foreach (var link in remoteLinks)
            {
                if (skipUsers.Contains(link.UserId) || skipRoles.Contains(link.RoleId))
                {
                    continue;
                }

                if (localKeys.Contains((link.UserId, link.RoleId)))
                {
                    continue;
                }

                _local.UserRoles.Add(new IdentityUserRole<Guid> { UserId = link.UserId, RoleId = link.RoleId });
            }

            await _local.SaveChangesAsync(cancellationToken);
        }
    }

    private static byte[]? ReadBaseRowVersion(string payload)
    {
        try
        {
            using var document = JsonDocument.Parse(payload);
            if (!document.RootElement.TryGetProperty(SyncPayloadKeys.BaseRowVersion, out var element) ||
                element.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var value = element.GetString();
            return string.IsNullOrEmpty(value) ? null : Convert.FromBase64String(value);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task ApplyRemoteToLocalAsync(SyncQueueItem item, CancellationToken cancellationToken)
    {
        switch (item.EntityType)
        {
            case SyncEntityTypes.Equipment:
                await CopyRemoteToLocalAsync<Equipment>(item.EntityId, cancellationToken);
                break;
            case SyncEntityTypes.Employee:
                await CopyRemoteToLocalAsync<Employee>(item.EntityId, cancellationToken);
                break;
            case SyncEntityTypes.ProductionRecord:
                await CopyRemoteToLocalAsync<ProductionRecord>(item.EntityId, cancellationToken);
                break;
            case SyncEntityTypes.Incident:
                await CopyRemoteToLocalAsync<Incident>(item.EntityId, cancellationToken);
                break;
            case SyncEntityTypes.MaintenanceLog:
                await CopyRemoteToLocalAsync<MaintenanceLog>(item.EntityId, cancellationToken);
                break;
        }
    }

    private async Task CopyRemoteToLocalAsync<T>(Guid id, CancellationToken cancellationToken)
        where T : BaseEntity
    {
        var remote = await _remote.Set<T>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (remote is null)
        {
            return;
        }

        var remoteRowVersion = remote.RowVersion;
        var remoteUpdatedAtUtc = remote.UpdatedAtUtc;
        var remoteUpdatedBy = remote.UpdatedBy;

        using (_suppressor.Suppress())
        {
            var local = await _local.Set<T>()
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

            if (local is not null)
            {
                _local.Entry(local).CurrentValues.SetValues(remote);
                await _local.SaveChangesAsync(cancellationToken);
            }
            else
            {
                _local.Set<T>().Add(remote);
                await _local.SaveChangesAsync(cancellationToken);
            }

            await _local.Set<T>()
                .IgnoreQueryFilters()
                .Where(x => x.Id == id)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.RowVersion, remoteRowVersion)
                        .SetProperty(x => x.UpdatedAtUtc, remoteUpdatedAtUtc)
                        .SetProperty(x => x.UpdatedBy, remoteUpdatedBy),
                    cancellationToken);
        }
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}

public sealed class SyncConflictException : Exception
{
    public SyncConflictException(string message) : base(message)
    {
    }
}
