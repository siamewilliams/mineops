using System.Net.Sockets;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using MineOps.Application.Services;

namespace MineOps.Infrastructure.Services;

public sealed class ConnectivityService : IConnectivityService
{
    private const string CacheKey = "sync:connectivity";

    private readonly IMemoryCache _cache;
    private readonly string _host;
    private readonly int _port;
    private readonly int _timeoutMs;
    private readonly int _cacheSeconds;
    private readonly bool _enabled;

    public ConnectivityService(IMemoryCache cache, IConfiguration configuration)
    {
        _cache = cache;
        _enabled = configuration.GetValue("Sync:Enabled", true);
        _host = configuration.GetValue<string>("Sync:RemoteHost") ?? string.Empty;
        _port = configuration.GetValue("Sync:RemotePort", 3306);
        _timeoutMs = configuration.GetValue("Sync:ConnectivityTimeoutMs", 1200);
        _cacheSeconds = configuration.GetValue("Sync:ConnectivityCacheSeconds", 15);
    }

    public bool IsOnline => _cache.TryGetValue(CacheKey, out bool online) && online;

    public async Task<bool> IsOnlineAsync(CancellationToken cancellationToken = default)
    {
        if (!_enabled || string.IsNullOrWhiteSpace(_host))
        {
            return false;
        }

        if (_cache.TryGetValue(CacheKey, out bool cached))
        {
            return cached;
        }

        var online = await ProbeAsync(cancellationToken);
        _cache.Set(CacheKey, online, TimeSpan.FromSeconds(Math.Max(1, _cacheSeconds)));
        return online;
    }

    private async Task<bool> ProbeAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var client = new TcpClient();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(Math.Max(100, _timeoutMs));
            await client.ConnectAsync(_host, _port, timeout.Token);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }
}
