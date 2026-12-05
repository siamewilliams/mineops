using MineOps.Domain.Enums;

namespace MineOps.Domain.Entities;

public class ProductionRecord : BaseEntity
{
    public DateTime Date { get; set; } = DateTime.UtcNow;
    public Shift Shift { get; set; } = Shift.Day;
    public Guid EquipmentId { get; set; }
    public Equipment Equipment { get; set; } = null!;
    public Guid? EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public string OreType { get; set; } = "Copper";
    public decimal Tonnes { get; set; }
    public decimal TargetTonnes { get; set; }
    public decimal OreGrade { get; set; }
    public string? Notes { get; set; }

    public decimal TargetVariance => Tonnes - TargetTonnes;
    public decimal TargetAttainment => TargetTonnes <= 0 ? 0 : Math.Round(Tonnes / TargetTonnes * 100m, 1);
}
