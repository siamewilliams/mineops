using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using MineOps.Application;
using MineOps.Infrastructure;
using MineOps.Infrastructure.Identity;
using MineOps.Web.Health;
using Serilog;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((context, services, configuration) => configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext());

    builder.Services.AddApplication();
    builder.Services.AddInfrastructure(builder.Configuration);
    builder.Services.AddControllersWithViews();
    builder.Services.AddHealthChecks()
        .AddCheck<LocalDatabaseHealthCheck>("local-database")
        .AddCheck<SyncHealthCheck>("sync-queue");

    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownNetworks.Clear();
        options.KnownProxies.Clear();
    });

    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin"));
        options.AddPolicy("SupervisorUp", policy => policy.RequireRole("Admin", "Supervisor"));
        options.AddPolicy("SafetyOrAbove", policy => policy.RequireRole("Admin", "Supervisor", "SafetyOfficer"));
        options.AddPolicy("OperatorUp", policy => policy.RequireRole("Admin", "Supervisor", "Operator"));
        options.AddPolicy("ViewerUp", policy => policy.RequireRole("Admin", "Supervisor", "Operator", "SafetyOfficer", "Viewer"));
    });

    builder.Services.ConfigureApplicationCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    });

    var app = builder.Build();

    using (var scope = app.Services.CreateScope())
    {
        await DbInitializer.SeedAsync(scope.ServiceProvider);
    }

    await RemoteDatabaseInitializer.EnsureCreatedAsync(app.Services);

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Home/Error");
        app.UseHsts();
    }

    app.UseForwardedHeaders();
    app.UseSerilogRequestLogging();

    if (!app.Environment.IsDevelopment())
    {
        app.UseHttpsRedirection();
    }

    app.UseStaticFiles();
    app.Use(async (context, next) =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
        context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        await next();
    });
    app.UseStatusCodePagesWithReExecute("/Home/Error", "?statusCode={0}");
    app.UseRouting();
    app.UseAuthentication();
    app.UseAuthorization();

    static Task WriteHealthResponse(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString(),
            checks = report.Entries.Select(entry => new
            {
                name = entry.Key,
                status = entry.Value.Status.ToString(),
                description = entry.Value.Description
            })
        };
        return context.Response.WriteAsJsonAsync(payload);
    }

    var healthOptions = new HealthCheckOptions { ResponseWriter = WriteHealthResponse };

    app.MapHealthChecks("/health", healthOptions).AllowAnonymous();
    app.MapHealthChecks("/health/ready", new HealthCheckOptions
    {
        Predicate = check => check.Name == "local-database",
        ResponseWriter = WriteHealthResponse
    }).AllowAnonymous();

    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}");

    Log.Information("MineOps started. Local SQLite database and identity store are ready.");
    await app.RunAsync();
}
catch (Exception exception)
{
    Log.Fatal(exception, "MineOps failed to start.");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
