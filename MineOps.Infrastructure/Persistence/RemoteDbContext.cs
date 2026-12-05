using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MineOps.Domain.Entities;

namespace MineOps.Infrastructure.Persistence;

public sealed class RemoteDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public RemoteDbContext(DbContextOptions<RemoteDbContext> options) : base(options)
    {
    }

    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<ProductionRecord> ProductionRecords => Set<ProductionRecord>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<MaintenanceLog> MaintenanceLogs => Set<MaintenanceLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyMineOpsModel();
        modelBuilder.ApplyIdentityModel();
    }
}
