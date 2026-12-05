namespace MineOps.Application.Services;

public interface IConnectivityService
{
    bool IsOnline { get; }
    Task<bool> IsOnlineAsync(CancellationToken cancellationToken = default);
}
