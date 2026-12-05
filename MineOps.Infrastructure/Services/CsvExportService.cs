using System.Globalization;
using System.Text;
using CsvHelper;
using CsvHelper.Configuration;
using CsvHelper.Configuration.Attributes;
using MineOps.Application.Services;
using MineOps.Domain.Entities;

namespace MineOps.Infrastructure.Services;

public sealed class CsvExportService : ICsvExportService
{
    private static readonly CsvConfiguration Configuration = new(CultureInfo.InvariantCulture)
    {
        HasHeaderRecord = true
    };

    public byte[] ExportEquipment(IEnumerable<Equipment> items)
    {
        var records = items.Select(x => new EquipmentExport
        {
            Code = x.Code,
            Name = x.Name,
            Type = x.Type.ToString(),
            Status = x.Status.ToString(),
            Manufacturer = x.Manufacturer,
            Model = x.Model,
            Year = x.Year,
            SerialNumber = x.SerialNumber,
            OperatingHours = x.OperatingHours,
            LastServiceDate = x.LastServiceDate?.ToString("yyyy-MM-dd"),
            NextServiceDate = x.NextServiceDate?.ToString("yyyy-MM-dd"),
            Location = x.Location,
            IsDeleted = x.IsDeleted
        });

        return Write(records);
    }

    public byte[] ExportProduction(IEnumerable<ProductionRecord> items)
    {
        var records = items.Select(x => new ProductionExport
        {
            Date = x.Date.ToString("yyyy-MM-dd"),
            Shift = x.Shift.ToString(),
            Equipment = x.Equipment.Name,
            Operator = x.Employee?.FullName ?? string.Empty,
            OreType = x.OreType,
            Tonnes = x.Tonnes,
            TargetTonnes = x.TargetTonnes,
            TargetVariance = x.TargetVariance,
            TargetAttainment = x.TargetAttainment,
            OreGrade = x.OreGrade,
            Notes = x.Notes
        });

        return Write(records);
    }

    public byte[] ExportIncidents(IEnumerable<Incident> items)
    {
        var records = items.Select(x => new IncidentExport
        {
            Reference = x.Reference,
            Title = x.Title,
            OccurredAtUtc = x.OccurredAtUtc.ToString("yyyy-MM-dd HH:mm"),
            Severity = x.Severity.ToString(),
            Status = x.Status.ToString(),
            Location = x.Location,
            Equipment = x.Equipment?.Name ?? string.Empty,
            Description = x.Description,
            Resolution = x.Resolution,
            ResolvedAtUtc = x.ResolvedAtUtc?.ToString("yyyy-MM-dd HH:mm")
        });

        return Write(records);
    }

    private static byte[] Write<T>(IEnumerable<T> records)
    {
        using var stream = new MemoryStream();
        using (var writer = new StreamWriter(stream, new UTF8Encoding(true), 1024, leaveOpen: true))
        using (var csv = new CsvWriter(writer, Configuration))
        {
            csv.WriteRecords(records);
        }

        return stream.ToArray();
    }

    private sealed class EquipmentExport
    {
        [Name("Code")]
        public string Code { get; set; } = string.Empty;

        [Name("Name")]
        public string Name { get; set; } = string.Empty;

        [Name("Type")]
        public string Type { get; set; } = string.Empty;

        [Name("Status")]
        public string Status { get; set; } = string.Empty;

        [Name("Manufacturer")]
        public string? Manufacturer { get; set; }

        [Name("Model")]
        public string? Model { get; set; }

        [Name("Year")]
        public int? Year { get; set; }

        [Name("Serial Number")]
        public string? SerialNumber { get; set; }

        [Name("Operating Hours")]
        public decimal OperatingHours { get; set; }

        [Name("Last Service")]
        public string? LastServiceDate { get; set; }

        [Name("Next Service")]
        public string? NextServiceDate { get; set; }

        [Name("Location")]
        public string? Location { get; set; }

        [Name("Deleted")]
        public bool IsDeleted { get; set; }
    }

    private sealed class ProductionExport
    {
        [Name("Date")]
        public string Date { get; set; } = string.Empty;

        [Name("Shift")]
        public string Shift { get; set; } = string.Empty;

        [Name("Equipment")]
        public string Equipment { get; set; } = string.Empty;

        [Name("Operator")]
        public string Operator { get; set; } = string.Empty;

        [Name("Ore Type")]
        public string OreType { get; set; } = string.Empty;

        [Name("Tonnes")]
        public decimal Tonnes { get; set; }

        [Name("Target Tonnes")]
        public decimal TargetTonnes { get; set; }

        [Name("Variance")]
        public decimal TargetVariance { get; set; }

        [Name("Attainment %")]
        public decimal TargetAttainment { get; set; }

        [Name("Ore Grade %")]
        public decimal OreGrade { get; set; }

        [Name("Notes")]
        public string? Notes { get; set; }
    }

    private sealed class IncidentExport
    {
        [Name("Reference")]
        public string Reference { get; set; } = string.Empty;

        [Name("Title")]
        public string Title { get; set; } = string.Empty;

        [Name("Occurred At (UTC)")]
        public string OccurredAtUtc { get; set; } = string.Empty;

        [Name("Severity")]
        public string Severity { get; set; } = string.Empty;

        [Name("Status")]
        public string Status { get; set; } = string.Empty;

        [Name("Location")]
        public string? Location { get; set; }

        [Name("Equipment")]
        public string Equipment { get; set; } = string.Empty;

        [Name("Description")]
        public string Description { get; set; } = string.Empty;

        [Name("Resolution")]
        public string? Resolution { get; set; }

        [Name("Resolved At (UTC)")]
        public string? ResolvedAtUtc { get; set; }
    }
}
