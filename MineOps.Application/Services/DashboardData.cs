namespace MineOps.Application.Services;

public sealed class DashboardData
{
    public decimal TonnesToday { get; set; }
    public decimal TonnesThisMonth { get; set; }
    public int ActiveEquipment { get; set; }
    public int EquipmentInMaintenance { get; set; }
    public int OpenIncidents { get; set; }
    public int CriticalIncidents { get; set; }
    public decimal AverageOreGrade { get; set; }
    public decimal MaintenanceCostThisMonth { get; set; }
    public int EmployeesOnShift { get; set; }
    public List<ChartPoint> ProductionTrend { get; set; } = new();
    public List<ChartPoint> EquipmentStatus { get; set; } = new();
    public List<RecentActivity> RecentActivity { get; set; } = new();
}

public sealed class ChartPoint
{
    public string Label { get; set; } = string.Empty;
    public decimal Value { get; set; }
}

public sealed class RecentActivity
{
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public DateTime TimestampUtc { get; set; }
    public string Icon { get; set; } = "activity";
    public string Tone { get; set; } = "primary";
}
