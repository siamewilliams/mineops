using MineOps.Domain.Enums;

namespace MineOps.Domain.Entities;

public class Incident : BaseEntity
{
    public string Reference { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public IncidentSeverity Severity { get; set; } = IncidentSeverity.Low;
    public IncidentStatus Status { get; set; } = IncidentStatus.Open;
    public string Description { get; set; } = string.Empty;
    public string? Location { get; set; }
    public Guid? EquipmentId { get; set; }
    public Equipment? Equipment { get; set; }
    public Guid? ReportedById { get; set; }
    public Employee? ReportedBy { get; set; }
    public string? PhotoPath { get; set; }
    public string? Resolution { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }
    public string? ResolvedBy { get; set; }
}
