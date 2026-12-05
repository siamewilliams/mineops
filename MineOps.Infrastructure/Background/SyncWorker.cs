using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MineOps.Application.Services;

namespace MineOps.Infrastructure.Background;

public sealed class SyncWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SyncWorker> _logger;

    public SyncWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<SyncWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var initialDelay = TimeSpan.FromSeconds(Math.Max(0, _configuration.GetValue("Sync:InitialDelaySeconds", 10)));
        var interval = TimeSpan.FromSeconds(Math.Max(15, _configuration.GetValue("Sync:IntervalSeconds", 60)));

        await Task.Delay(initialDelay, stoppingToken);
        _logger.LogInformation("Background sync worker started with a {Interval} interval.", interval);

        await RunSyncAsync(stoppingToken);

        using var timer = new PeriodicTimer(interval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunSyncAsync(stoppingToken);
        }
    }

    private async Task RunSyncAsync(CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<ISyncEngine>();

        try
        {
            var result = await engine.SyncPendingAsync(stoppingToken);
            if (result.Processed > 0 || result.Failed > 0 || result.Conflicts > 0)
            {
                _logger.LogInformation(
                    "Background sync: {Processed} processed, {Failed} failed, {Conflicts} conflict(s), {Skipped} skipped.",
                    result.Processed, result.Failed, result.Conflicts, result.Skipped);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Unhandled error in background sync worker.");
        }
    }
}
