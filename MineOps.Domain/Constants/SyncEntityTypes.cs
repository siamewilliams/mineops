namespace MineOps.Domain.Constants;

public static class SyncEntityTypes
{
    public const string Equipment = "Equipment";
    public const string Employee = "Employee";
    public const string ProductionRecord = "ProductionRecord";
    public const string Incident = "Incident";
    public const string MaintenanceLog = "MaintenanceLog";

    public const string ApplicationUser = "ApplicationUser";
    public const string IdentityRole = "IdentityRole";
    public const string IdentityUserRole = "IdentityUserRole";

    public static readonly HashSet<string> BusinessEntities = new(StringComparer.Ordinal)
    {
        Equipment,
        Employee,
        ProductionRecord,
        Incident,
        MaintenanceLog
    };

    public static readonly HashSet<string> All = new(StringComparer.Ordinal)
    {
        Equipment,
        Employee,
        ProductionRecord,
        Incident,
        MaintenanceLog,
        ApplicationUser,
        IdentityRole,
        IdentityUserRole
    };
}
