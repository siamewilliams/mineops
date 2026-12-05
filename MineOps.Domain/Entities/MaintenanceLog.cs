using MineOps.Domain.Enums;

namespace MineOps.Domain.Entities;

public class MaintenanceLog : BaseEntity
{
    public Guid EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public MaintenanceType Type { get; set; }
    public DateTime PerformedAtUtc { get; set; } = DateTime.UtcNow;
    public string Description { get; set; } = string.Empty;
    public decimal Cost { get; set; }
    public int? OperatingHours { get; set; }
    public string? PerformedBy { get; set; }
    public string? Vendor { get; set; }
}
