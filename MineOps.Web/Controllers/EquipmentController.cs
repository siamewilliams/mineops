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
public sealed class EquipmentController : BaseController
{
    private const int PageSize = 15;

    private readonly LocalDbContext _db;
    private readonly IValidator<Equipment> _validator;
    private readonly ICsvExportService _csvExport;

    public EquipmentController(LocalDbContext db, IValidator<Equipment> validator, ICsvExportService csvExport)
    {
        _db = db;
        _validator = validator;
        _csvExport = csvExport;
    }

    public async Task<IActionResult> Index(string? search, EquipmentStatus? status, int page = 1, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(search, status);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(x => x.Code)
            .Skip((Math.Max(1, page) - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        PopulateFilters(search, status);
        return View(PagedResult<Equipment>.Create(items, total, page, PageSize));
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var equipment = await _db.Equipment
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return equipment is null ? NotFound() : View(equipment);
    }

    [Authorize(Policy = "OperatorUp")]
    public IActionResult Create()
    {
        PopulateFilters();
        return View(new Equipment { Status = EquipmentStatus.Operational });
    }

    [HttpPost]
    [Authorize(Policy = "OperatorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Equipment input, CancellationToken cancellationToken)
    {
        var validation = await _validator.ValidateAsync(input, cancellationToken);
        AddValidationErrors(validation);

        if (await CodeExistsAsync(input.Code, null, cancellationToken))
        {
            ModelState.AddModelError(nameof(input.Code), "An equipment with this code already exists.");
        }

        if (!ModelState.IsValid)
        {
            PopulateFilters();
            return View(input);
        }

        input.Id = Guid.NewGuid();
        _db.Equipment.Add(input);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess($"Equipment {input.Code} was created and queued for sync.");
        return RedirectToAction(nameof(Details), new { id = input.Id });
    }

    [Authorize(Policy = "OperatorUp")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken = default)
    {
        var equipment = await _db.Equipment.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (equipment is null)
        {
            return NotFound();
        }

        PopulateFilters();
        return View(equipment);
    }

    [HttpPost]
    [Authorize(Policy = "OperatorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, Equipment input, CancellationToken cancellationToken)
    {
        var equipment = await _db.Equipment.FindAsync(new object[] { id }, cancellationToken);
        if (equipment is null)
        {
            return NotFound();
        }

        var validation = await _validator.ValidateAsync(input, cancellationToken);
        AddValidationErrors(validation);

        if (await CodeExistsAsync(input.Code, id, cancellationToken))
        {
            ModelState.AddModelError(nameof(input.Code), "An equipment with this code already exists.");
        }

        if (!ModelState.IsValid)
        {
            PopulateFilters();
            return View(input);
        }

        _db.Entry(equipment).OriginalValues[nameof(Equipment.RowVersion)] = input.RowVersion ?? Array.Empty<byte>();
        CopyValues(input, equipment);

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            NotifySuccess($"Equipment {equipment.Code} was updated and queued for sync.");
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (DbUpdateConcurrencyException)
        {
            ModelState.AddModelError(string.Empty, "This record was changed by another user. Reload and try again.");
            PopulateFilters();
            return View(input);
        }
    }

    [Authorize(Policy = "SupervisorUp")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var equipment = await _db.Equipment.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return equipment is null ? NotFound() : View(equipment);
    }

    [HttpPost]
    [ActionName("Delete")]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(Guid id, CancellationToken cancellationToken)
    {
        var equipment = await _db.Equipment.FindAsync(new object[] { id }, cancellationToken);
        if (equipment is null)
        {
            return NotFound();
        }

        _db.Equipment.Remove(equipment);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess($"Equipment {equipment.Code} was moved to the archive and queued for sync.");
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = "ViewerUp")]
    public async Task<IActionResult> ExportCsv(string? search, EquipmentStatus? status, CancellationToken cancellationToken = default)
    {
        var items = await BuildQuery(search, status).OrderBy(x => x.Code).ToListAsync(cancellationToken);
        return CsvFile(_csvExport.ExportEquipment(items), CsvFileName("equipment-register"));
    }

    private IQueryable<Equipment> BuildQuery(string? search, EquipmentStatus? status)
    {
        var query = _db.Equipment.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                x.Code.Contains(term) || x.Name.Contains(term) ||
                (x.Manufacturer != null && x.Manufacturer.Contains(term)) ||
                (x.Location != null && x.Location.Contains(term)));
        }

        if (status.HasValue)
        {
            query = query.Where(x => x.Status == status.Value);
        }

        return query;
    }

    private async Task<bool> CodeExistsAsync(string code, Guid? currentId, CancellationToken cancellationToken)
    {
        var normalized = code.Trim();
        return await _db.Equipment
            .IgnoreQueryFilters()
            .AnyAsync(x => x.Code.ToLower() == normalized.ToLower() && x.Id != currentId, cancellationToken);
    }

    private void PopulateFilters(string? search = null, EquipmentStatus? status = null)
    {
        ViewBag.Search = search;
        ViewBag.Status = status;
        ViewBag.Statuses = EnumSelectList<EquipmentStatus>();
        ViewBag.Types = EnumSelectList<EquipmentType>();
    }

    private static void CopyValues(Equipment source, Equipment target)
    {
        target.Code = source.Code.Trim();
        target.Name = source.Name.Trim();
        target.Type = source.Type;
        target.Status = source.Status;
        target.Manufacturer = source.Manufacturer;
        target.Model = source.Model;
        target.Year = source.Year;
        target.SerialNumber = source.SerialNumber;
        target.OperatingHours = source.OperatingHours;
        target.LastServiceDate = source.LastServiceDate;
        target.NextServiceDate = source.NextServiceDate;
        target.Location = source.Location;
        target.Notes = source.Notes;
    }
}
