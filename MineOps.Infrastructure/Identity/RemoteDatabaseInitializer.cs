using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MineOps.Application.Services;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Infrastructure.Identity;

public static class RemoteDatabaseInitializer
{
    public static async Task EnsureCreatedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var services = scope.ServiceProvider;
        var configuration = services.GetRequiredService<IConfiguration>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("RemoteDatabaseInitializer");

        if (!configuration.GetValue("Sync:AutoCreateRemote", true))
        {
            return;
        }

        var connectivity = services.GetRequiredService<IConnectivityService>();
        if (!await connectivity.IsOnlineAsync())
        {
            logger.LogInformation("Remote database initialization skipped because HQ is unreachable.");
            return;
        }

        try
        {
            var remote = services.GetRequiredService<RemoteDbContext>();
            await remote.Database.EnsureCreatedAsync();

            if (!await IdentitySchemaExistsAsync(remote))
            {
                if (await HasBusinessDataAsync(remote))
                {
                    logger.LogWarning(
                        "Remote database is missing the identity tables but contains business data. " +
                        "Automatic schema upgrade was skipped; recreate the remote database or add the identity tables manually.");
                    return;
                }

                await remote.Database.EnsureDeletedAsync();
                await remote.Database.EnsureCreatedAsync();
                logger.LogInformation("Remote database recreated with identity tables.");
            }

            await MirrorIdentityAsync(services, remote, logger);
            logger.LogInformation("Remote database is ready.");
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Remote database could not be initialized. Sync will retry when HQ is available.");
        }
    }

    private static async Task<bool> IdentitySchemaExistsAsync(RemoteDbContext remote)
    {
        try
        {
            await remote.Users.AsNoTracking().Take(1).ToListAsync();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> HasBusinessDataAsync(RemoteDbContext remote)
    {
        try
        {
            return await remote.Equipment.AnyAsync()
                   || await remote.Employees.AnyAsync()
                   || await remote.ProductionRecords.AnyAsync()
                   || await remote.Incidents.AnyAsync()
                   || await remote.MaintenanceLogs.AnyAsync();
        }
        catch
        {
            return true;
        }
    }

    private static async Task MirrorIdentityAsync(
        IServiceProvider services,
        RemoteDbContext remote,
        ILogger logger)
    {
        var local = services.GetRequiredService<LocalDbContext>();

        var roles = await local.Roles.AsNoTracking().ToListAsync();
        var remoteRoles = await remote.Roles.ToDictionaryAsync(x => x.Id);
        foreach (var role in roles)
        {
            if (remoteRoles.TryGetValue(role.Id, out var existing))
            {
                remote.Entry(existing).CurrentValues.SetValues(role);
            }
            else
            {
                remote.Roles.Add(role);
            }
        }

        await remote.SaveChangesAsync();

        var users = await local.Users.AsNoTracking().ToListAsync();
        var remoteUsers = await remote.Users.ToDictionaryAsync(x => x.Id);
        foreach (var user in users)
        {
            if (remoteUsers.TryGetValue(user.Id, out var existing))
            {
                remote.Entry(existing).CurrentValues.SetValues(user);
            }
            else
            {
                remote.Users.Add(user);
            }
        }

        await remote.SaveChangesAsync();

        var localLinks = await local.UserRoles.AsNoTracking()
            .Select(x => new { x.UserId, x.RoleId })
            .ToListAsync();
        var localKeys = localLinks.Select(x => (x.UserId, x.RoleId)).ToHashSet();

        var remoteLinks = await remote.UserRoles.ToListAsync();
        foreach (var link in remoteLinks)
        {
            if (!localKeys.Contains((link.UserId, link.RoleId)))
            {
                remote.UserRoles.Remove(link);
            }
        }

        foreach (var link in localLinks)
        {
            if (remoteLinks.All(x => x.UserId != link.UserId || x.RoleId != link.RoleId))
            {
                remote.UserRoles.Add(new IdentityUserRole<Guid> { UserId = link.UserId, RoleId = link.RoleId });
            }
        }

        await remote.SaveChangesAsync();

        logger.LogInformation(
            "Mirrored {Users} user(s), {Roles} role(s) and {Links} role assignment(s) to HQ.",
            users.Count, roles.Count, localLinks.Count);
    }
}
