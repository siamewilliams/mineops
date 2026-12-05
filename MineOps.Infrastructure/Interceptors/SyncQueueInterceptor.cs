using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MineOps.Application.Common;
using MineOps.Domain.Constants;
using MineOps.Domain.Contracts;
using MineOps.Domain.Entities;
using MineOps.Domain.Enums;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Infrastructure.Interceptors;

public sealed class SyncQueueInterceptor : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    private readonly IDataOperationSuppressor _suppressor;

    public SyncQueueInterceptor(IDataOperationSuppressor suppressor)
    {
        _suppressor = suppressor;
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        Apply(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        Apply(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void Apply(DbContext? context)
    {
        if (context is null || _suppressor.IsSuppressed)
        {
            return;
        }

        var queueItems = new List<SyncQueueItem>();

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            var entityType = ResolveEntityType(entry.Metadata.ClrType);
            if (entityType is null)
            {
                continue;
            }

            var operation = GetOperation(entry);
            if (operation is null)
            {
                continue;
            }

            var entityId = GetEntityId(entry, entityType, operation == SyncOperation.Delete);
            if (entityId is null)
            {
                continue;
            }

            queueItems.Add(new SyncQueueItem
            {
                EntityType = entityType,
                EntityId = entityId.Value,
                Operation = operation.Value,
                Payload = Serialize(entry, useOriginalValues: false),
                Status = SyncStatus.Pending,
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        foreach (var item in queueItems)
        {
            context.Set<SyncQueueItem>().Add(item);
        }
    }

    private static string? ResolveEntityType(Type clrType)
    {
        if (clrType == typeof(ApplicationUser))
        {
            return SyncEntityTypes.ApplicationUser;
        }

        if (clrType == typeof(IdentityRole<Guid>))
        {
            return SyncEntityTypes.IdentityRole;
        }

        if (clrType == typeof(IdentityUserRole<Guid>))
        {
            return SyncEntityTypes.IdentityUserRole;
        }

        return SyncEntityTypes.BusinessEntities.Contains(clrType.Name) ? clrType.Name : null;
    }

    private static Guid? GetEntityId(EntityEntry entry, string entityType, bool useOriginalValues)
    {
        var idName = entityType == SyncEntityTypes.IdentityUserRole ? "UserId" : "Id";
        var idProperty = entry.Properties.FirstOrDefault(x => x.Metadata.Name == idName);
        var idValue = idProperty is null ? null : GetValue(idProperty, useOriginalValues);
        return Guid.TryParse(idValue?.ToString(), out var entityId) ? entityId : null;
    }

    private static SyncOperation? GetOperation(EntityEntry entry)
    {
        if (entry.State == EntityState.Added)
        {
            return SyncOperation.Create;
        }

        if (entry.State == EntityState.Deleted)
        {
            return SyncOperation.Delete;
        }

        if (entry.State != EntityState.Modified)
        {
            return null;
        }

        if (entry.Entity is ISoftDeletable softDeletable && softDeletable.IsDeleted)
        {
            var original = entry.Property(nameof(ISoftDeletable.IsDeleted)).OriginalValue;
            if (original is false or null)
            {
                return SyncOperation.Delete;
            }
        }

        return SyncOperation.Update;
    }

    private static string Serialize(EntityEntry entry, bool useOriginalValues)
    {
        var values = new Dictionary<string, object?>();

        foreach (var property in entry.Properties)
        {
            values[property.Metadata.Name] = GetValue(property, useOriginalValues);
        }

        if (entry.State != EntityState.Added)
        {
            var rowVersion = entry.Properties
                .FirstOrDefault(x => x.Metadata.Name == nameof(BaseEntity.RowVersion));
            if (rowVersion is not null)
            {
                var original = GetValue(rowVersion, useOriginalValues: true) as byte[];
                if (original is { Length: > 0 })
                {
                    values[SyncPayloadKeys.BaseRowVersion] = Convert.ToBase64String(original);
                }
            }
        }

        return JsonSerializer.Serialize(values, JsonOptions);
    }

    private static object? GetValue(PropertyEntry property, bool useOriginalValues)
    {
        try
        {
            return useOriginalValues ? property.OriginalValue : property.CurrentValue;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
