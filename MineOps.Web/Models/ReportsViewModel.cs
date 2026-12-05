using MineOps.Application.Services;

namespace MineOps.Web.Models;

public sealed class ReportsViewModel
{
    public DateTime From { get; set; }
    public DateTime To { get; set; }
    public DashboardData Data { get; set; } = new();
    public List<ReportRow> ProductionByEquipment { get; set; } = new();
    public List<ReportRow> IncidentsBySeverity { get; set; } = new();
    public List<ReportRow> MaintenanceByType { get; set; } = new();
}

public sealed class ReportRow
{
    public string Label { get; set; } = string.Empty;
    public decimal Value { get; set; }
    public decimal Secondary { get; set; }
    public int Count { get; set; }
}
