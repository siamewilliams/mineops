using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using MineOps.Application.Common;
using MineOps.Domain.Contracts;
using MineOps.Domain.Entities;

namespace MineOps.Infrastructure.Interceptors;

public sealed class AuditInterceptor : SaveChangesInterceptor
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    private static readonly HashSet<string> SensitiveProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash",
        "SecurityStamp",
        "ConcurrencyStamp",
        "TwoFactorSecret",
        "AuthenticatorKey",
        "AccessFailedCount"
    };

    private readonly ICurrentUserService _currentUser;
    private readonly IDataOperationSuppressor _suppressor;

    public AuditInterceptor(ICurrentUserService currentUser, IDataOperationSuppressor suppressor)
    {
        _currentUser = currentUser;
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

        var entries = new List<AuditLogEntry>();

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            var action = GetAction(entry);
            if (action is null)
            {
                continue;
            }

            var entityType = entry.Metadata.ClrType;
            if (entityType == typeof(AuditLogEntry) || entityType == typeof(SyncQueueItem))
            {
                continue;
            }

            entries.Add(new AuditLogEntry
            {
                TimestampUtc = DateTime.UtcNow,
                UserId = _currentUser.UserId,
                UserName = _currentUser.UserName ?? "system",
                IpAddress = _currentUser.IpAddress,
                Action = action,
                EntityType = entityType.Name,
                EntityId = GetEntityId(entry),
                BeforeJson = action == "Create" ? "{}" : Serialize(entry, useOriginalValues: true),
                AfterJson = action == "Delete" ? "{}" : Serialize(entry, useOriginalValues: false)
            });
        }

        foreach (var entry in entries)
        {
            context.Set<AuditLogEntry>().Add(entry);
        }
    }

    private static string? GetAction(EntityEntry entry)
    {
        if (entry.State == EntityState.Added)
        {
            return "Create";
        }

        if (entry.State == EntityState.Deleted)
        {
            return "Delete";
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
                return "Delete";
            }
        }

        return "Update";
    }

    private static string GetEntityId(EntityEntry entry)
    {
        var idProperty = entry.Properties.FirstOrDefault(x => x.Metadata.Name == "Id");
        var value = idProperty is null ? null : GetValue(idProperty, useOriginalValues: false);
        return value?.ToString() ?? "unknown";
    }

    private static string Serialize(EntityEntry entry, bool useOriginalValues)
    {
        var values = new Dictionary<string, object?>();

        foreach (var property in entry.Properties)
        {
            if (SensitiveProperties.Contains(property.Metadata.Name))
            {
                continue;
            }

            values[property.Metadata.Name] = GetValue(property, useOriginalValues);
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
