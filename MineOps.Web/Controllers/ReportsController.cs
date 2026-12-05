using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MineOps.Application.Services;
using MineOps.Domain.Enums;
using MineOps.Infrastructure.Persistence;
using MineOps.Web.Models;

namespace MineOps.Web.Controllers;

[Authorize(Policy = "ViewerUp")]
public sealed class ReportsController : BaseController
{
    private readonly LocalDbContext _db;
    private readonly IDashboardService _dashboardService;

    public ReportsController(LocalDbContext db, IDashboardService dashboardService)
    {
        _db = db;
        _dashboardService = dashboardService;
    }

    public async Task<IActionResult> Index(DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default)
    {
        var start = (from ?? DateTime.UtcNow.AddDays(-29)).Date;
        var end = (to ?? DateTime.UtcNow).Date;
        if (end < start)
        {
            (start, end) = (end, start);
        }

        var endExclusive = end.AddDays(1);
        var model = new ReportsViewModel
        {
            From = start,
            To = end,
            Data = await _dashboardService.GetReportDataAsync(start, end, cancellationToken),
            ProductionByEquipment = await GetProductionByEquipmentAsync(start, endExclusive, cancellationToken),
            IncidentsBySeverity = await GetIncidentsBySeverityAsync(start, endExclusive, cancellationToken),
            MaintenanceByType = await GetMaintenanceByTypeAsync(start, endExclusive, cancellationToken)
        };

        return View(model);
    }

    private async Task<List<ReportRow>> GetProductionByEquipmentAsync(
        DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        var rows = await _db.ProductionRecords
            .Where(x => x.Date >= from && x.Date < to)
            .GroupBy(x => new { x.Equipment.Code, x.Equipment.Name })
            .Select(x => new ReportRow
            {
                Label = x.Key.Code + " · " + x.Key.Name,
                Value = (decimal)(x.Sum(y => (double?)y.Tonnes) ?? 0d),
                Secondary = (decimal)(x.Average(y => (double?)y.OreGrade) ?? 0d),
                Count = x.Count()
            })
            .ToListAsync(cancellationToken);

        return rows.OrderByDescending(x => x.Value).ToList();
    }

    private async Task<List<ReportRow>> GetIncidentsBySeverityAsync(
        DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        var rows = await _db.Incidents
            .Where(x => x.OccurredAtUtc >= from && x.OccurredAtUtc < to)
            .GroupBy(x => x.Severity)
            .Select(x => new ReportRow
            {
                Label = x.Key.ToString(),
                Count = x.Count()
            })
            .ToListAsync(cancellationToken);

        return Enum.GetValues<IncidentSeverity>()
            .Select(severity => rows.FirstOrDefault(x => x.Label == severity.ToString())
                                ?? new ReportRow { Label = severity.ToString() })
            .ToList();
    }

    private async Task<List<ReportRow>> GetMaintenanceByTypeAsync(
        DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        var rows = await _db.MaintenanceLogs
            .Where(x => x.PerformedAtUtc >= from && x.PerformedAtUtc < to)
            .GroupBy(x => x.Type)
            .Select(x => new ReportRow
            {
                Label = x.Key.ToString(),
                Value = (decimal)(x.Sum(y => (double?)y.Cost) ?? 0d),
                Count = x.Count()
            })
            .ToListAsync(cancellationToken);

        return Enum.GetValues<MaintenanceType>()
            .Select(type => rows.FirstOrDefault(x => x.Label == type.ToString())
                            ?? new ReportRow { Label = type.ToString() })
            .ToList();
    }
}
