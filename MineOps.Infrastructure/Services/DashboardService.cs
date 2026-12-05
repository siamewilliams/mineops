using Microsoft.EntityFrameworkCore;
using MineOps.Application.Services;
using MineOps.Domain.Enums;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Infrastructure.Services;

public sealed class DashboardService : IDashboardService
{
    private readonly LocalDbContext _db;

    public DashboardService(LocalDbContext db)
    {
        _db = db;
    }

    public async Task<DashboardData> GetDashboardDataAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var today = now.Date;
        var tomorrow = today.AddDays(1);
        var monthStart = new DateTime(now.Year, now.Month, 1);

        var data = new DashboardData
        {
            TonnesToday = (decimal)(await _db.ProductionRecords
                .Where(x => x.Date >= today && x.Date < tomorrow)
                .SumAsync(x => (double?)x.Tonnes, cancellationToken) ?? 0d),
            TonnesThisMonth = (decimal)(await _db.ProductionRecords
                .Where(x => x.Date >= monthStart && x.Date < tomorrow)
                .SumAsync(x => (double?)x.Tonnes, cancellationToken) ?? 0d),
            ActiveEquipment = await _db.Equipment.CountAsync(x => x.Status == EquipmentStatus.Operational, cancellationToken),
            EquipmentInMaintenance = await _db.Equipment.CountAsync(
                x => x.Status == EquipmentStatus.Maintenance || x.Status == EquipmentStatus.Down, cancellationToken),
            OpenIncidents = await _db.Incidents.CountAsync(
                x => x.Status == IncidentStatus.Open || x.Status == IncidentStatus.UnderInvestigation, cancellationToken),
            CriticalIncidents = await _db.Incidents.CountAsync(
                x => x.Severity == IncidentSeverity.Critical &&
                     x.Status != IncidentStatus.Resolved && x.Status != IncidentStatus.Closed, cancellationToken),
            AverageOreGrade = (decimal)(await _db.ProductionRecords
                .Where(x => x.Date >= monthStart && x.Date < tomorrow)
                .AverageAsync(x => (double?)x.OreGrade, cancellationToken) ?? 0d),
            MaintenanceCostThisMonth = (decimal)(await _db.MaintenanceLogs
                .Where(x => x.PerformedAtUtc >= monthStart && x.PerformedAtUtc < tomorrow)
                .SumAsync(x => (double?)x.Cost, cancellationToken) ?? 0d),
            EmployeesOnShift = await _db.Employees.CountAsync(x => x.IsActive, cancellationToken)
        };

        await LoadChartsAsync(data, today.AddDays(-6), tomorrow, cancellationToken);
        data.RecentActivity = await LoadRecentActivityAsync(cancellationToken);
        return data;
    }

    public async Task<DashboardData> GetReportDataAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        var start = from.Date;
        var endExclusive = to.Date.AddDays(1);

        var data = new DashboardData
        {
            TonnesThisMonth = (decimal)(await _db.ProductionRecords
                .Where(x => x.Date >= start && x.Date < endExclusive)
                .SumAsync(x => (double?)x.Tonnes, cancellationToken) ?? 0d),
            ActiveEquipment = await _db.Equipment.CountAsync(x => x.Status == EquipmentStatus.Operational, cancellationToken),
            EquipmentInMaintenance = await _db.Equipment.CountAsync(
                x => x.Status == EquipmentStatus.Maintenance || x.Status == EquipmentStatus.Down, cancellationToken),
            OpenIncidents = await _db.Incidents.CountAsync(
                x => x.Status == IncidentStatus.Open || x.Status == IncidentStatus.UnderInvestigation, cancellationToken),
            CriticalIncidents = await _db.Incidents.CountAsync(
                x => x.Severity == IncidentSeverity.Critical &&
                     x.Status != IncidentStatus.Resolved && x.Status != IncidentStatus.Closed, cancellationToken),
            AverageOreGrade = (decimal)(await _db.ProductionRecords
                .Where(x => x.Date >= start && x.Date < endExclusive)
                .AverageAsync(x => (double?)x.OreGrade, cancellationToken) ?? 0d),
            MaintenanceCostThisMonth = (decimal)(await _db.MaintenanceLogs
                .Where(x => x.PerformedAtUtc >= start && x.PerformedAtUtc < endExclusive)
                .SumAsync(x => (double?)x.Cost, cancellationToken) ?? 0d),
            EmployeesOnShift = await _db.Employees.CountAsync(x => x.IsActive, cancellationToken)
        };

        await LoadChartsAsync(data, start, endExclusive, cancellationToken);
        data.RecentActivity = await LoadRecentActivityAsync(cancellationToken);
        return data;
    }

    private async Task LoadChartsAsync(DashboardData data, DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        var grouped = await _db.ProductionRecords
            .Where(x => x.Date >= from && x.Date < to)
            .GroupBy(x => x.Date.Date)
            .Select(x => new { Date = x.Key, Tonnes = x.Sum(y => (double?)y.Tonnes) ?? 0d })
            .OrderBy(x => x.Date)
            .ToListAsync(cancellationToken);

        var byDate = grouped.ToDictionary(x => x.Date, x => x.Tonnes);
        var trend = new List<ChartPoint>();

        for (var date = from.Date; date < to; date = date.AddDays(1))
        {
            trend.Add(new ChartPoint
            {
                Label = date.ToString("ddd d/M"),
                Value = (decimal)byDate.GetValueOrDefault(date)
            });
        }

        data.ProductionTrend = trend;

        var statusCounts = await _db.Equipment
            .GroupBy(x => x.Status)
            .Select(x => new { Status = x.Key, Count = x.Count() })
            .ToListAsync(cancellationToken);

        data.EquipmentStatus = Enum.GetValues<EquipmentStatus>()
            .Select(status => new ChartPoint
            {
                Label = SplitCamelCase(status.ToString()),
                Value = statusCounts.FirstOrDefault(x => x.Status == status)?.Count ?? 0
            })
            .Where(x => x.Value > 0)
            .ToList();
    }

    private async Task<List<RecentActivity>> LoadRecentActivityAsync(CancellationToken cancellationToken)
    {
        var production = await _db.ProductionRecords
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(3)
            .Select(x => new RecentActivity
            {
                Title = "Production recorded",
                Description = $"{x.Tonnes:N1} t from {x.Equipment.Name}",
                TimestampUtc = x.CreatedAtUtc,
                Icon = "chart",
                Tone = "good"
            })
            .ToListAsync(cancellationToken);

        var incidents = await _db.Incidents
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(3)
            .Select(x => new RecentActivity
            {
                Title = $"{x.Severity} incident",
                Description = x.Title,
                TimestampUtc = x.CreatedAtUtc,
                Icon = "alert",
                Tone = x.Severity == IncidentSeverity.Critical ? "bad" : "warn"

            })
            .ToListAsync(cancellationToken);

        var maintenance = await _db.MaintenanceLogs
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(2)
            .Select(x => new RecentActivity
            {
                Title = "Maintenance logged",
                Description = $"{x.Type} · {x.Equipment.Name}",
                TimestampUtc = x.CreatedAtUtc,
                Icon = "wrench",
                Tone = "info"
            })
            .ToListAsync(cancellationToken);

        return production
            .Concat(incidents)
            .Concat(maintenance)
            .OrderByDescending(x => x.TimestampUtc)
            .Take(7)
            .ToList();
    }

    private static string SplitCamelCase(string value)
    {
        return string.Concat(value.Select((character, index) =>
            index > 0 && char.IsUpper(character) ? " " + character : character.ToString()));
    }
}

