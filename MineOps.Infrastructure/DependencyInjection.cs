using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MineOps.Application.Common;
using MineOps.Application.Services;
using MineOps.Infrastructure.Background;
using MineOps.Infrastructure.Common;
using MineOps.Infrastructure.Identity;
using MineOps.Infrastructure.Interceptors;
using MineOps.Infrastructure.Persistence;
using MineOps.Infrastructure.Services;

namespace MineOps.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddMemoryCache();

        services.AddSingleton<ICurrentUserService, CurrentUserService>();
        services.AddSingleton<IDataOperationSuppressor, DataOperationSuppressor>();
        services.AddSingleton<EntityMetadataInterceptor>();
        services.AddSingleton<SoftDeleteInterceptor>();
        services.AddSingleton<AuditInterceptor>();
        services.AddSingleton<SyncQueueInterceptor>();

        services.AddDbContext<LocalDbContext>((provider, options) =>
        {
            options.UseSqlite(
                configuration.GetConnectionString("LocalDb") ?? "Data Source=mineops_local.db",
                sqlite => sqlite.CommandTimeout(30));

            options.AddInterceptors(
                provider.GetRequiredService<EntityMetadataInterceptor>(),
                provider.GetRequiredService<SoftDeleteInterceptor>(),
                provider.GetRequiredService<AuditInterceptor>(),
                provider.GetRequiredService<SyncQueueInterceptor>());
        });

        services.AddDbContext<RemoteDbContext>(options =>
        {
            var connection = configuration.GetConnectionString("RemoteDb")
                             ?? "Server=localhost;Port=3306;Database=mineops_hq;User=root;Password=;";
            var serverVersion = configuration.GetValue("Database:RemoteServerVersion", "8.0.36-mysql");
            options.UseMySql(connection, ServerVersion.Parse(serverVersion), mysql => mysql.CommandTimeout(30));
        });

        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.User.RequireUniqueEmail = true;
                options.SignIn.RequireConfirmedAccount = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddEntityFrameworkStores<LocalDbContext>()
            .AddDefaultTokenProviders();

        services.AddSingleton<IConnectivityService, ConnectivityService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<ICsvExportService, CsvExportService>();
        services.AddScoped<ISyncEngine, SyncEngine>();
        services.AddHostedService<SyncWorker>();

        return services;
    }
}
