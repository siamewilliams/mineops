namespace MineOps.Application.Services;

public interface ICsvExportService
{
    byte[] ExportEquipment(IEnumerable<Domain.Entities.Equipment> items);
    byte[] ExportProduction(IEnumerable<Domain.Entities.ProductionRecord> items);
    byte[] ExportIncidents(IEnumerable<Domain.Entities.Incident> items);
}
