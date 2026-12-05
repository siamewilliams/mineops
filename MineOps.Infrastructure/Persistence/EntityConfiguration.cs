using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using MineOps.Domain.Entities;

namespace MineOps.Infrastructure.Persistence;

public static class EntityConfiguration
{
    public static void ApplyMineOpsModel(this ModelBuilder modelBuilder)
    {
        ConfigureEquipment(modelBuilder);
        ConfigureEmployee(modelBuilder);
        ConfigureProductionRecord(modelBuilder);
        ConfigureIncident(modelBuilder);
        ConfigureMaintenanceLog(modelBuilder);
        ConfigureInfrastructureEntities(modelBuilder);
    }

    public static void ApplyIdentityModel(this ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ApplicationUser>(entity =>
        {
            entity.ToTable("AppUsers");
            entity.Property(x => x.FullName).HasMaxLength(160);
            entity.Property(x => x.JobTitle).HasMaxLength(100);
        });

        modelBuilder.Entity<IdentityRole<Guid>>(entity => entity.ToTable("AppRoles"));
        modelBuilder.Entity<IdentityUserRole<Guid>>(entity => entity.ToTable("AppUserRoles"));
        modelBuilder.Entity<IdentityUserClaim<Guid>>(entity => entity.ToTable("AppUserClaims"));
        modelBuilder.Entity<IdentityUserLogin<Guid>>(entity => entity.ToTable("AppUserLogins"));
        modelBuilder.Entity<IdentityRoleClaim<Guid>>(entity => entity.ToTable("AppRoleClaims"));
        modelBuilder.Entity<IdentityUserToken<Guid>>(entity => entity.ToTable("AppUserTokens"));
    }

    private static void ConfigureEquipment(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Equipment>(entity =>
        {
            entity.ToTable("Equipment");
            entity.HasKey(x => x.Id);
            entity.HasQueryFilter(x => !x.IsDeleted);
            entity.Property(x => x.Code).IsRequired().HasMaxLength(32);
            entity.Property(x => x.Name).IsRequired().HasMaxLength(128);
            entity.Property(x => x.Manufacturer).HasMaxLength(100);
            entity.Property(x => x.Model).HasMaxLength(100);
            entity.Property(x => x.SerialNumber).HasMaxLength(100);
            entity.Property(x => x.Location).HasMaxLength(100);
            entity.Property(x => x.Notes).HasMaxLength(2000);
            entity.Property(x => x.OperatingHours).HasPrecision(18, 2);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => x.Status);
            entity.HasIndex(x => x.NextServiceDate);
        });
    }

    private static void ConfigureEmployee(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Employee>(entity =>
        {
            entity.ToTable("Employees");
            entity.HasKey(x => x.Id);
            entity.HasQueryFilter(x => !x.IsDeleted);
            entity.Property(x => x.EmployeeNumber).IsRequired().HasMaxLength(32);
            entity.Property(x => x.FirstName).IsRequired().HasMaxLength(80);
            entity.Property(x => x.LastName).IsRequired().HasMaxLength(80);
            entity.Property(x => x.JobTitle).IsRequired().HasMaxLength(100);
            entity.Property(x => x.Department).IsRequired().HasMaxLength(100);
            entity.Property(x => x.Email).HasMaxLength(256);
            entity.Property(x => x.Phone).HasMaxLength(40);
            entity.Property(x => x.Notes).HasMaxLength(2000);
            entity.HasIndex(x => x.EmployeeNumber).IsUnique();
            entity.HasIndex(x => x.Department);
        });
    }

    private static void ConfigureProductionRecord(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ProductionRecord>(entity =>
        {
            entity.ToTable("ProductionRecords");
            entity.HasKey(x => x.Id);
            entity.HasQueryFilter(x => !x.IsDeleted);
            entity.Property(x => x.OreType).IsRequired().HasMaxLength(80);
            entity.Property(x => x.Notes).HasMaxLength(2000);
            entity.Property(x => x.Tonnes).HasPrecision(18, 3);
            entity.Property(x => x.TargetTonnes).HasPrecision(18, 3);
            entity.Property(x => x.OreGrade).HasPrecision(18, 3);
            entity.HasIndex(x => x.Date);
            entity.HasIndex(x => x.EquipmentId);
            entity.HasOne(x => x.Equipment)
                .WithMany(x => x.ProductionRecords)
                .HasForeignKey(x => x.EquipmentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Employee)
                .WithMany(x => x.ProductionRecords)
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureIncident(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Incident>(entity =>
        {
            entity.ToTable("Incidents");
            entity.HasKey(x => x.Id);
            entity.HasQueryFilter(x => !x.IsDeleted);
            entity.Property(x => x.Reference).IsRequired().HasMaxLength(32);
            entity.Property(x => x.Title).IsRequired().HasMaxLength(160);
            entity.Property(x => x.Description).IsRequired();
            entity.Property(x => x.Location).HasMaxLength(120);
            entity.Property(x => x.PhotoPath).HasMaxLength(2048);
            entity.Property(x => x.Resolution);
            entity.HasIndex(x => x.Reference).IsUnique();
            entity.HasIndex(x => x.OccurredAtUtc);
            entity.HasIndex(x => x.Severity);
            entity.HasOne(x => x.Equipment)
                .WithMany(x => x.Incidents)
                .HasForeignKey(x => x.EquipmentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ReportedBy)
                .WithMany(x => x.ReportedIncidents)
                .HasForeignKey(x => x.ReportedById)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureMaintenanceLog(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MaintenanceLog>(entity =>
        {
            entity.ToTable("MaintenanceLogs");
            entity.HasKey(x => x.Id);
            entity.HasQueryFilter(x => !x.IsDeleted);
            entity.Property(x => x.Description).IsRequired();
            entity.Property(x => x.Cost).HasPrecision(18, 2);
            entity.Property(x => x.PerformedBy).HasMaxLength(100);
            entity.Property(x => x.Vendor).HasMaxLength(100);
            entity.HasIndex(x => x.EquipmentId);
            entity.HasIndex(x => x.PerformedAtUtc);
            entity.HasOne(x => x.Equipment)
                .WithMany(x => x.MaintenanceLogs)
                .HasForeignKey(x => x.EquipmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void ConfigureInfrastructureEntities(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(BaseEntity).IsAssignableFrom(entityType.ClrType))
            {
                continue;
            }

            modelBuilder.Entity(entityType.ClrType)
                .Property(nameof(BaseEntity.RowVersion))
                .IsRequired()
                .HasMaxLength(8)
                .IsConcurrencyToken()
                .ValueGeneratedNever();
        }

        modelBuilder.Entity<SyncQueueItem>(entity =>
        {
            entity.ToTable("SyncQueue");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EntityType).IsRequired().HasMaxLength(64);
            entity.Property(x => x.Payload).IsRequired();
            entity.Property(x => x.Error).HasMaxLength(4000);
            entity.HasIndex(x => new { x.Status, x.NextRetryAtUtc });
            entity.HasIndex(x => new { x.EntityType, x.EntityId });
        });

        modelBuilder.Entity<AuditLogEntry>(entity =>
        {
            entity.ToTable("AuditLog");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Action).IsRequired().HasMaxLength(32);
            entity.Property(x => x.EntityType).IsRequired().HasMaxLength(64);
            entity.Property(x => x.EntityId).IsRequired().HasMaxLength(64);
            entity.HasIndex(x => x.TimestampUtc);
            entity.HasIndex(x => x.EntityType);
        });
    }
}
