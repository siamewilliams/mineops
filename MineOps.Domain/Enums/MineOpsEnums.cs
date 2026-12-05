namespace MineOps.Domain.Enums;

public enum EquipmentType
{
    Truck,
    Excavator,
    Drill,
    Loader,
    Bulldozer,
    Conveyor,
    Crusher,
    SupportVehicle
}

public enum EquipmentStatus
{
    Operational,
    InService,
    Maintenance,
    Down,
    Retired
}

public enum Shift
{
    Day,
    Night
}

public enum IncidentSeverity
{
    Low,
    Medium,
    High,
    Critical
}

public enum IncidentStatus
{
    Open,
    UnderInvestigation,
    Resolved,
    Closed
}

public enum MaintenanceType
{
    Preventive,
    Breakdown,
    Inspection,
    Overhaul
}

public enum SyncOperation
{
    Create,
    Update,
    Delete
}

public enum SyncStatus
{
    Pending,
    InProgress,
    Completed,
    Failed,
    Conflict
}
