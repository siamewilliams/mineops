using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MineOps.Application.Common;
using MineOps.Domain.Entities;
using MineOps.Domain.Enums;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Infrastructure.Identity;

public static class DbInitializer
{
    private static readonly string[] Roles = { "Admin", "Supervisor", "Operator", "SafetyOfficer", "Viewer" };

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<LocalDbContext>();
        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var suppressor = services.GetRequiredService<IDataOperationSuppressor>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");

        await db.Database.EnsureCreatedAsync();

        using (suppressor.Suppress())
        {
            await SeedRolesAsync(roleManager);
            await SeedUsersAsync(userManager, logger);
            await SeedOperationsAsync(db);
        }
    }

    private static async Task SeedRolesAsync(RoleManager<IdentityRole<Guid>> roleManager)
    {
        foreach (var role in Roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<Guid>(role) { Id = SeedId("role", role) });
            }
        }
    }

    private static async Task SeedUsersAsync(UserManager<ApplicationUser> userManager, ILogger logger)
    {
        var users = new[]
        {
            new { Email = "admin@mineops.local", Password = "Admin@123", Role = "Admin", Name = "System Administrator", JobTitle = "Mineops Administrator" },
            new { Email = "supervisor@mineops.local", Password = "Supervisor@123", Role = "Supervisor", Name = "Daniel Phiri", JobTitle = "Operations Supervisor" },
            new { Email = "operator@mineops.local", Password = "Operator@123", Role = "Operator", Name = "Chileshe Mwamba", JobTitle = "Heavy Equipment Operator" },
            new { Email = "safety@mineops.local", Password = "Safety@123", Role = "SafetyOfficer", Name = "Rebecca Zulu", JobTitle = "Safety Officer" },
            new { Email = "viewer@mineops.local", Password = "Viewer@123", Role = "Viewer", Name = "Grace Siame", JobTitle = "Mining Engineer" }
        };

        foreach (var seed in users)
        {
            var user = await userManager.FindByEmailAsync(seed.Email);
            if (user is null)
            {
                user = new ApplicationUser
                {
                    Id = SeedId("user", seed.Email),
                    UserName = seed.Email,
                    Email = seed.Email,
                    EmailConfirmed = true,
                    FullName = seed.Name,
                    JobTitle = seed.JobTitle,
                    IsActive = true
                };

                var created = await userManager.CreateAsync(user, seed.Password);
                if (!created.Succeeded)
                {
                    logger.LogWarning("Could not seed user {Email}: {Errors}", seed.Email,
                        string.Join(", ", created.Errors.Select(x => x.Description)));
                    continue;
                }
            }

            if (!await userManager.IsInRoleAsync(user, seed.Role))
            {
                await userManager.AddToRoleAsync(user, seed.Role);
            }
        }
    }

    private static async Task SeedOperationsAsync(LocalDbContext db)
    {
        if (await db.Equipment.IgnoreQueryFilters().AnyAsync())
        {
            return;
        }

        var equipment = new List<Equipment>
        {
            NewEquipment("EQ-001", "CAT 797F Haul Truck", EquipmentType.Truck, EquipmentStatus.Operational, "Caterpillar", "797F", 2019, 12480, "Pit A"),
            NewEquipment("EQ-002", "Komatsu PC4000 Excavator", EquipmentType.Excavator, EquipmentStatus.Operational, "Komatsu", "PC4000", 2020, 9820, "Pit A"),
            NewEquipment("EQ-003", "Epiroc D65 Drill Rig", EquipmentType.Drill, EquipmentStatus.Maintenance, "Epiroc", "D65", 2021, 6410, "Bench 12"),
            NewEquipment("EQ-004", "Volvo A45G Articulated Truck", EquipmentType.Truck, EquipmentStatus.Operational, "Volvo", "A45G", 2022, 4230, "Pit B"),
            NewEquipment("EQ-005", "Hitachi EX2500 Excavator", EquipmentType.Excavator, EquipmentStatus.Down, "Hitachi", "EX2500", 2017, 18760, "Workshop"),
            NewEquipment("EQ-006", "Sandvik DT922i Jumbo", EquipmentType.Drill, EquipmentStatus.Operational, "Sandvik", "DT922i", 2023, 2180, "Underground")
        };

        var employees = new List<Employee>
        {
            NewEmployee("EMP-001", "Chileshe", "Mwamba", "Equipment Operator", "Production", -820),
            NewEmployee("EMP-002", "Daniel", "Phiri", "Operations Supervisor", "Operations", -1100),
            NewEmployee("EMP-003", "Rebecca", "Zulu", "Safety Officer", "Safety", -640),
            NewEmployee("EMP-004", "John", "Phiri", "Maintenance Technician", "Maintenance", -730),
            NewEmployee("EMP-005", "Grace", "Siame", "Mining Engineer", "Engineering", -480)
        };

        db.Equipment.AddRange(equipment);
        db.Employees.AddRange(employees);

        var today = DateTime.UtcNow.Date;
        var production = new List<ProductionRecord>();

        for (var day = 6; day >= 0; day--)
        {
            var date = today.AddDays(-day);
            for (var shiftIndex = 0; shiftIndex < 2; shiftIndex++)
            {
                var equipmentIndex = (day + shiftIndex) % equipment.Count;
                var tonnes = 1280m + ((day * 83 + shiftIndex * 147) % 520);
                production.Add(new ProductionRecord
                {
                    Id = SeedId("production", $"{date:yyyyMMdd}:{shiftIndex}:{equipment[equipmentIndex].Code}"),
                    Date = date.AddHours(shiftIndex == 0 ? 8 : 20),
                    Shift = shiftIndex == 0 ? Shift.Day : Shift.Night,
                    EquipmentId = equipment[equipmentIndex].Id,
                    EmployeeId = employees[(day + shiftIndex) % employees.Count].Id,
                    OreType = shiftIndex == 0 ? "Copper Sulphide" : "Copper Oxide",
                    Tonnes = tonnes,
                    TargetTonnes = 1500m,
                    OreGrade = 1.8m + ((day * 7 + shiftIndex * 11) % 15) / 10m,
                    CreatedAtUtc = date.AddHours(22),
                    CreatedBy = "seed"
                });
            }
        }

        db.ProductionRecords.AddRange(production);

        var incidents = new List<Incident>
        {
            NewIncident("INC-001", "Hydraulic leak on haul truck", IncidentSeverity.High, IncidentStatus.Open, -2, equipment[0].Id, employees[0].Id),
            NewIncident("INC-002", "Ground fall near bench 12", IncidentSeverity.Critical, IncidentStatus.UnderInvestigation, -5, equipment[2].Id, employees[2].Id),
            NewIncident("INC-003", "Near miss at crusher intake", IncidentSeverity.Medium, IncidentStatus.Resolved, -9, equipment[4].Id, employees[1].Id)
        };

        incidents[2].Resolution = "Area barricaded and signage installed. Toolbox talk completed with the crew.";
        incidents[2].ResolvedAtUtc = DateTime.UtcNow.AddDays(-8);
        incidents[2].ResolvedBy = "Rebecca Zulu";
        db.Incidents.AddRange(incidents);

        db.MaintenanceLogs.AddRange(
            NewMaintenance(equipment[2], MaintenanceType.Preventive, -3, 1850m, "Routine hydraulic service and filter replacement."),
            NewMaintenance(equipment[4], MaintenanceType.Breakdown, -6, 12400m, "Engine overhaul after unexpected shutdown."),
            NewMaintenance(equipment[0], MaintenanceType.Inspection, -1, 450m, "Pre-shift inspection and brake check."),
            NewMaintenance(equipment[3], MaintenanceType.Overhaul, -14, 8900m, "Transmission overhaul and tyre rotation."));

        await db.SaveChangesAsync();
    }

    private static Equipment NewEquipment(
        string code, string name, EquipmentType type, EquipmentStatus status,
        string manufacturer, string model, int year, decimal hours, string location)
    {
        return new Equipment
        {
            Id = SeedId("equipment", code),
            Code = code,
            Name = name,
            Type = type,
            Status = status,
            Manufacturer = manufacturer,
            Model = model,
            Year = year,
            OperatingHours = hours,
            Location = location,
            LastServiceDate = DateTime.UtcNow.AddDays(-30),
            NextServiceDate = DateTime.UtcNow.AddDays(60),
            CreatedBy = "seed"
        };
    }

    private static Employee NewEmployee(
        string number, string firstName, string lastName, string title, string department, int hireOffsetDays)
    {
        return new Employee
        {
            Id = SeedId("employee", number),
            EmployeeNumber = number,
            FirstName = firstName,
            LastName = lastName,
            JobTitle = title,
            Department = department,
            Email = $"{firstName.ToLowerInvariant()}.{lastName.ToLowerInvariant()}@mineops.local",
            HireDate = DateTime.UtcNow.AddDays(hireOffsetDays),
            IsActive = true,
            CreatedBy = "seed"
        };
    }

    private static Incident NewIncident(
        string reference, string title, IncidentSeverity severity, IncidentStatus status,
        int offsetDays, Guid equipmentId, Guid reportedById)
    {
        return new Incident
        {
            Id = SeedId("incident", reference),
            Reference = reference,
            Title = title,
            Severity = severity,
            Status = status,
            Description = $"Reported during routine operations. {title} requires follow-up and documentation.",
            OccurredAtUtc = DateTime.UtcNow.AddDays(offsetDays),
            Location = "Open pit",
            EquipmentId = equipmentId,
            ReportedById = reportedById,
            CreatedBy = "seed"
        };
    }

    private static MaintenanceLog NewMaintenance(
        Equipment equipment, MaintenanceType type, int offsetDays, decimal cost, string description)
    {
        return new MaintenanceLog
        {
            Id = SeedId("maintenance", $"{equipment.Code}:{type}:{offsetDays}"),
            EquipmentId = equipment.Id,
            Type = type,
            PerformedAtUtc = DateTime.UtcNow.AddDays(offsetDays),
            Description = description,
            Cost = cost,
            OperatingHours = (int)equipment.OperatingHours,
            PerformedBy = "Workshop Team",
            Vendor = "MineOps Maintenance",
            CreatedBy = "seed"
        };
    }

    private static Guid SeedId(string kind, string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"mineops:{kind}:{key.ToLowerInvariant()}"));
        return new Guid(hash.AsSpan(0, 16));
    }
}
