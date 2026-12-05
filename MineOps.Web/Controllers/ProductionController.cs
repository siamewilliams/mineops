using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MineOps.Application.Common;
using MineOps.Application.Services;
using MineOps.Domain.Entities;
using MineOps.Domain.Enums;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Web.Controllers;

[Authorize]
public sealed class ProductionController : BaseController
{
    private const int PageSize = 15;

    private readonly LocalDbContext _db;
    private readonly IValidator<ProductionRecord> _validator;
    private readonly ICsvExportService _csvExport;

    public ProductionController(LocalDbContext db, IValidator<ProductionRecord> validator, ICsvExportService csvExport)
    {
        _db = db;
        _validator = validator;
        _csvExport = csvExport;
    }

    public async Task<IActionResult> Index(
        string? search, Shift? shift, Guid? equipmentId, int page = 1, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(search, shift, equipmentId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .Include(x => x.Equipment)
            .Include(x => x.Employee)
            .OrderByDescending(x => x.Date)
            .Skip((Math.Max(1, page) - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        await PopulateFiltersAsync(search, shift, equipmentId);
        return View(PagedResult<ProductionRecord>.Create(items, total, page, PageSize));
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var record = await _db.ProductionRecords
            .AsNoTracking()
            .Include(x => x.Equipment)
            .Include(x => x.Employee)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return record is null ? NotFound() : View(record);
    }

    [Authorize(Policy = "OperatorUp")]
    public async Task<IActionResult> Create(CancellationToken cancellationToken = default)
    {
        var model = new ProductionRecord
        {
            Date = DateTime.UtcNow.Date,
            Shift = DateTime.UtcNow.Hour >= 18 || DateTime.UtcNow.Hour < 6 ? Shift.Night : Shift.Day,
            OreType = "Copper Sulphide",
            TargetTonnes = 1500m
        };

        await PopulateFiltersAsync();
        return View(model);
    }

    [HttpPost]
    [Authorize(Policy = "OperatorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(ProductionRecord model, CancellationToken cancellationToken)
    {
        var validation = await _validator.ValidateAsync(model, cancellationToken);
        AddValidationErrors(validation);
        await ValidateReferencesAsync(model, cancellationToken);

        if (!ModelState.IsValid)
        {
            await PopulateFiltersAsync();
            return View(model);
        }

        model.Id = Guid.NewGuid();
        _db.ProductionRecords.Add(model);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess($"Production record of {model.Tonnes:N1} tonnes was saved and queued for sync.");
        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    [Authorize(Policy = "OperatorUp")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken = default)
    {
        var record = await _db.ProductionRecords.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (record is null)
        {
            return NotFound();
        }

        await PopulateFiltersAsync();
        return View(record);
    }

    [HttpPost]
    [Authorize(Policy = "OperatorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, ProductionRecord model, CancellationToken cancellationToken)
    {
        var record = await _db.ProductionRecords.FindAsync(new object[] { id }, cancellationToken);
        if (record is null)
        {
            return NotFound();
        }

        var validation = await _validator.ValidateAsync(model, cancellationToken);
        AddValidationErrors(validation);
        await ValidateReferencesAsync(model, cancellationToken);

        if (!ModelState.IsValid)
        {
            await PopulateFiltersAsync();
            return View(model);
        }

        _db.Entry(record).OriginalValues[nameof(ProductionRecord.RowVersion)] = model.RowVersion ?? Array.Empty<byte>();
        record.Date = model.Date;
        record.Shift = model.Shift;
        record.EquipmentId = model.EquipmentId;
        record.EmployeeId = model.EmployeeId;
        record.OreType = model.OreType.Trim();
        record.Tonnes = model.Tonnes;
        record.TargetTonnes = model.TargetTonnes;
        record.OreGrade = model.OreGrade;
        record.Notes = model.Notes;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            NotifySuccess("Production record was updated and queued for sync.");
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (DbUpdateConcurrencyException)
        {
            ModelState.AddModelError(string.Empty, "This record was changed by another user. Reload and try again.");
            await PopulateFiltersAsync();
            return View(model);
        }
    }

    [Authorize(Policy = "SupervisorUp")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var record = await _db.ProductionRecords
            .AsNoTracking()
            .Include(x => x.Equipment)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return record is null ? NotFound() : View(record);
    }

    [HttpPost]
    [ActionName("Delete")]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(Guid id, CancellationToken cancellationToken)
    {
        var record = await _db.ProductionRecords.FindAsync(new object[] { id }, cancellationToken);
        if (record is null)
        {
            return NotFound();
        }

        _db.ProductionRecords.Remove(record);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess("Production record was archived and queued for sync.");
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = "ViewerUp")]
    public async Task<IActionResult> ExportCsv(
        string? search, Shift? shift, Guid? equipmentId, CancellationToken cancellationToken = default)
    {
        var items = await BuildQuery(search, shift, equipmentId)
            .Include(x => x.Equipment)
            .Include(x => x.Employee)
            .OrderByDescending(x => x.Date)
            .ToListAsync(cancellationToken);
        return CsvFile(_csvExport.ExportProduction(items), CsvFileName("production-report"));
    }

    private IQueryable<ProductionRecord> BuildQuery(string? search, Shift? shift, Guid? equipmentId)
    {
        var query = _db.ProductionRecords.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                x.OreType.Contains(term) ||
                (x.Notes != null && x.Notes.Contains(term)) ||
                x.Equipment.Code.Contains(term));
        }

        if (shift.HasValue)
        {
            query = query.Where(x => x.Shift == shift.Value);
        }

        if (equipmentId.HasValue)
        {
            query = query.Where(x => x.EquipmentId == equipmentId.Value);
        }

        return query;
    }

    private async Task ValidateReferencesAsync(ProductionRecord model, CancellationToken cancellationToken)
    {
        if (!await _db.Equipment.AnyAsync(x => x.Id == model.EquipmentId, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.EquipmentId), "Select a valid equipment.");
        }

        if (model.EmployeeId.HasValue &&
            !await _db.Employees.AnyAsync(x => x.Id == model.EmployeeId.Value, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.EmployeeId), "Select a valid operator.");
        }
    }

    private async Task PopulateFiltersAsync(string? search = null, Shift? shift = null, Guid? equipmentId = null)
    {
        ViewBag.Search = search;
        ViewBag.Shift = shift;
        ViewBag.EquipmentId = equipmentId;
        ViewBag.Shifts = EnumSelectList<Shift>();
        ViewBag.Equipment = await _db.Equipment
            .OrderBy(x => x.Code)
            .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = x.Id.ToString(),
                Text = $"{x.Code} · {x.Name}"
            })
            .ToListAsync();
        ViewBag.Employees = await _db.Employees
            .Where(x => x.IsActive)
            .OrderBy(x => x.FirstName)
            .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = x.Id.ToString(),
                Text = x.FirstName + " " + x.LastName
            })
            .ToListAsync();
    }
}
