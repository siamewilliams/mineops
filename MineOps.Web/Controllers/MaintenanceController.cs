using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MineOps.Application.Common;
using MineOps.Domain.Entities;
using MineOps.Domain.Enums;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Web.Controllers;

[Authorize]
public sealed class MaintenanceController : BaseController
{
    private const int PageSize = 15;

    private readonly LocalDbContext _db;
    private readonly IValidator<MaintenanceLog> _validator;

    public MaintenanceController(LocalDbContext db, IValidator<MaintenanceLog> validator)
    {
        _db = db;
        _validator = validator;
    }

    public async Task<IActionResult> Index(
        string? search, MaintenanceType? type, Guid? equipmentId, int page = 1, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(search, type, equipmentId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .Include(x => x.Equipment)
            .OrderByDescending(x => x.PerformedAtUtc)
            .Skip((Math.Max(1, page) - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        await PopulateFiltersAsync(search, type, equipmentId);
        return View(PagedResult<MaintenanceLog>.Create(items, total, page, PageSize));
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var log = await _db.MaintenanceLogs
            .AsNoTracking()
            .Include(x => x.Equipment)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return log is null ? NotFound() : View(log);
    }

    [Authorize(Policy = "OperatorUp")]
    public async Task<IActionResult> Create(Guid? equipmentId = null, CancellationToken cancellationToken = default)
    {
        var model = new MaintenanceLog
        {
            EquipmentId = equipmentId ?? Guid.Empty,
            PerformedAtUtc = DateTime.UtcNow,
            Type = MaintenanceType.Preventive
        };

        await PopulateFiltersAsync();
        return View(model);
    }

    [HttpPost]
    [Authorize(Policy = "OperatorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(MaintenanceLog model, CancellationToken cancellationToken)
    {
        var validation = await _validator.ValidateAsync(model, cancellationToken);
        AddValidationErrors(validation);
        await ValidateEquipmentAsync(model.EquipmentId, cancellationToken);

        if (!ModelState.IsValid)
        {
            await PopulateFiltersAsync();
            return View(model);
        }

        model.Id = Guid.NewGuid();
        _db.MaintenanceLogs.Add(model);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess("Maintenance log was saved and queued for sync.");
        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    [Authorize(Policy = "OperatorUp")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken = default)
    {
        var log = await _db.MaintenanceLogs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (log is null)
        {
            return NotFound();
        }

        await PopulateFiltersAsync();
        return View(log);
    }

    [HttpPost]
    [Authorize(Policy = "OperatorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, MaintenanceLog model, CancellationToken cancellationToken)
    {
        var log = await _db.MaintenanceLogs.FindAsync(new object[] { id }, cancellationToken);
        if (log is null)
        {
            return NotFound();
        }

        var validation = await _validator.ValidateAsync(model, cancellationToken);
        AddValidationErrors(validation);
        await ValidateEquipmentAsync(model.EquipmentId, cancellationToken);

        if (!ModelState.IsValid)
        {
            await PopulateFiltersAsync();
            return View(model);
        }

        _db.Entry(log).OriginalValues[nameof(MaintenanceLog.RowVersion)] = model.RowVersion ?? Array.Empty<byte>();
        log.EquipmentId = model.EquipmentId;
        log.Type = model.Type;
        log.PerformedAtUtc = model.PerformedAtUtc;
        log.Description = model.Description;
        log.Cost = model.Cost;
        log.OperatingHours = model.OperatingHours;
        log.PerformedBy = model.PerformedBy;
        log.Vendor = model.Vendor;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            NotifySuccess("Maintenance log was updated and queued for sync.");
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
        var log = await _db.MaintenanceLogs
            .AsNoTracking()
            .Include(x => x.Equipment)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return log is null ? NotFound() : View(log);
    }

    [HttpPost]
    [ActionName("Delete")]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(Guid id, CancellationToken cancellationToken)
    {
        var log = await _db.MaintenanceLogs.FindAsync(new object[] { id }, cancellationToken);
        if (log is null)
        {
            return NotFound();
        }

        _db.MaintenanceLogs.Remove(log);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess("Maintenance log was archived and queued for sync.");
        return RedirectToAction(nameof(Index));
    }

    private IQueryable<MaintenanceLog> BuildQuery(string? search, MaintenanceType? type, Guid? equipmentId)
    {
        var query = _db.MaintenanceLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                x.Description.Contains(term) ||
                (x.Vendor != null && x.Vendor.Contains(term)) ||
                x.Equipment.Code.Contains(term));
        }

        if (type.HasValue)
        {
            query = query.Where(x => x.Type == type.Value);
        }

        if (equipmentId.HasValue)
        {
            query = query.Where(x => x.EquipmentId == equipmentId.Value);
        }

        return query;
    }

    private async Task ValidateEquipmentAsync(Guid equipmentId, CancellationToken cancellationToken)
    {
        if (!await _db.Equipment.AnyAsync(x => x.Id == equipmentId, cancellationToken))
        {
            ModelState.AddModelError(nameof(MaintenanceLog.EquipmentId), "Select a valid equipment.");
        }
    }

    private async Task PopulateFiltersAsync(string? search = null, MaintenanceType? type = null, Guid? equipmentId = null)
    {
        ViewBag.Search = search;
        ViewBag.Type = type;
        ViewBag.EquipmentId = equipmentId;
        ViewBag.Types = EnumSelectList<MaintenanceType>();
        ViewBag.Equipment = await _db.Equipment
            .OrderBy(x => x.Code)
            .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = x.Id.ToString(),
                Text = $"{x.Code} · {x.Name}"
            })
            .ToListAsync();
    }
}
