namespace MineOps.Application.Services;

public interface IDashboardService
{
    Task<DashboardData> GetDashboardDataAsync(CancellationToken cancellationToken = default);
    Task<DashboardData> GetReportDataAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);
}
