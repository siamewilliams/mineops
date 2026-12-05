using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MineOps.Application.Common;
using MineOps.Application.Services;
using MineOps.Domain.Entities;
using MineOps.Domain.Enums;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Web.Controllers;

[Authorize]
public sealed class IncidentsController : BaseController
{
    private const int PageSize = 15;
    private const long MaxPhotoBytes = 5 * 1024 * 1024;
    private static readonly string[] AllowedExtensions = { ".jpg", ".jpeg", ".png", ".pdf" };

    private readonly LocalDbContext _db;
    private readonly IValidator<Incident> _validator;
    private readonly ICsvExportService _csvExport;
    private readonly IWebHostEnvironment _environment;
    private readonly ICurrentUserService _currentUser;

    public IncidentsController(
        LocalDbContext db,
        IValidator<Incident> validator,
        ICsvExportService csvExport,
        IWebHostEnvironment environment,
        ICurrentUserService currentUser)
    {
        _db = db;
        _validator = validator;
        _csvExport = csvExport;
        _environment = environment;
        _currentUser = currentUser;
    }

    public async Task<IActionResult> Index(
        string? search, IncidentSeverity? severity, IncidentStatus? status, int page = 1, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(search, severity, status);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.OccurredAtUtc)
            .Skip((Math.Max(1, page) - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        await PopulateFiltersAsync(search, severity, status);
        return View(PagedResult<Incident>.Create(items, total, page, PageSize));
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var incident = await _db.Incidents
            .AsNoTracking()
            .Include(x => x.Equipment)
            .Include(x => x.ReportedBy)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return incident is null ? NotFound() : View(incident);
    }

    [Authorize(Policy = "OperatorUp")]
    public async Task<IActionResult> Create(CancellationToken cancellationToken = default)
    {
        var model = new Incident
        {
            Reference = await GenerateReferenceAsync(cancellationToken),
            OccurredAtUtc = DateTime.UtcNow,
            Severity = IncidentSeverity.Low,
            Status = IncidentStatus.Open
        };

        await PopulateFiltersAsync();
        return View(model);
    }

    [HttpPost]
    [Authorize(Policy = "OperatorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Incident model, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(model.Reference))
        {
            model.Reference = await GenerateReferenceAsync(cancellationToken);
        }

        model.PhotoPath = await SavePhotoAsync(Request.Form.Files.GetFile("Photo"), cancellationToken);
        var validation = await _validator.ValidateAsync(model, cancellationToken);
        AddValidationErrors(validation);

        if (!ModelState.IsValid)
        {
            await PopulateFiltersAsync();
            return View(model);
        }

        model.Id = Guid.NewGuid();
        model.ReportedById ??= await GetEmployeeIdForCurrentUserAsync(cancellationToken);
        _db.Incidents.Add(model);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess($"Incident {model.Reference} was reported and queued for sync.");
        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    [Authorize(Policy = "SafetyOrAbove")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken = default)
    {
        var incident = await _db.Incidents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (incident is null)
        {
            return NotFound();
        }

        await PopulateFiltersAsync();
        return View(incident);
    }

    [HttpPost]
    [Authorize(Policy = "SafetyOrAbove")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, Incident model, CancellationToken cancellationToken)
    {
        var incident = await _db.Incidents.FindAsync(new object[] { id }, cancellationToken);
        if (incident is null)
        {
            return NotFound();
        }

        var uploadedPath = await SavePhotoAsync(Request.Form.Files.GetFile("Photo"), cancellationToken);
        if (uploadedPath is not null)
        {
            model.PhotoPath = uploadedPath;
        }

        var validation = await _validator.ValidateAsync(model, cancellationToken);
        AddValidationErrors(validation);

        if (!ModelState.IsValid)
        {
            await PopulateFiltersAsync();
            return View(model);
        }

        _db.Entry(incident).OriginalValues[nameof(Incident.RowVersion)] = model.RowVersion ?? Array.Empty<byte>();

        var wasResolved = incident.Status is IncidentStatus.Resolved or IncidentStatus.Closed;
        incident.Reference = model.Reference.Trim();
        incident.Title = model.Title.Trim();
        incident.OccurredAtUtc = model.OccurredAtUtc;
        incident.Severity = model.Severity;
        incident.Status = model.Status;
        incident.Description = model.Description;
        incident.Location = model.Location;
        incident.EquipmentId = model.EquipmentId;
        incident.ReportedById = model.ReportedById;
        incident.PhotoPath = model.PhotoPath;
        incident.Resolution = model.Resolution;

        if (model.Status is IncidentStatus.Resolved or IncidentStatus.Closed && !wasResolved)
        {
            incident.ResolvedAtUtc = DateTime.UtcNow;
            incident.ResolvedBy = _currentUser.UserName ?? "system";
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            NotifySuccess($"Incident {incident.Reference} was updated.");
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (DbUpdateConcurrencyException)
        {
            ModelState.AddModelError(string.Empty, "This incident was changed by another user. Reload and try again.");
            await PopulateFiltersAsync();
            return View(model);
        }
    }

    [Authorize(Policy = "SupervisorUp")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var incident = await _db.Incidents.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return incident is null ? NotFound() : View(incident);
    }

    [HttpPost]
    [ActionName("Delete")]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(Guid id, CancellationToken cancellationToken)
    {
        var incident = await _db.Incidents.FindAsync(new object[] { id }, cancellationToken);
        if (incident is null)
        {
            return NotFound();
        }

        _db.Incidents.Remove(incident);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess($"Incident {incident.Reference} was archived.");
        return RedirectToAction(nameof(Index));
    }

    [Authorize(Policy = "ViewerUp")]
    public async Task<IActionResult> ExportCsv(
        string? search, IncidentSeverity? severity, IncidentStatus? status, CancellationToken cancellationToken = default)
    {
        var items = await BuildQuery(search, severity, status)
            .Include(x => x.Equipment)
            .OrderByDescending(x => x.OccurredAtUtc)
            .ToListAsync(cancellationToken);
        return CsvFile(_csvExport.ExportIncidents(items), CsvFileName("incident-report"));
    }

    private IQueryable<Incident> BuildQuery(string? search, IncidentSeverity? severity, IncidentStatus? status)
    {
        var query = _db.Incidents.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                x.Reference.Contains(term) || x.Title.Contains(term) ||
                (x.Location != null && x.Location.Contains(term)));
        }

        if (severity.HasValue)
        {
            query = query.Where(x => x.Severity == severity.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(x => x.Status == status.Value);
        }

        return query;
    }

    private async Task<string> GenerateReferenceAsync(CancellationToken cancellationToken)
    {
        var year = DateTime.UtcNow.Year;
        var count = await _db.Incidents.IgnoreQueryFilters().CountAsync(x => x.Reference.StartsWith($"INC-{year}-"), cancellationToken);
        return $"INC-{year}-{count + 1:0000}";
    }

    private async Task<Guid?> GetEmployeeIdForCurrentUserAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_currentUser.UserId))
        {
            return null;
        }

        var email = _currentUser.UserName;
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        return await _db.Employees
            .Where(x => x.Email != null && x.Email.ToLower() == email.ToLower())
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private async Task<string?> SavePhotoAsync(IFormFile? file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return null;
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(extension))
        {
            ModelState.AddModelError("Photo", "Only JPG, PNG and PDF files are allowed.");
            return null;
        }

        if (file.Length > MaxPhotoBytes)
        {
            ModelState.AddModelError("Photo", "Attachments must be 5 MB or smaller.");
            return null;
        }

        var directory = Path.Combine(_environment.WebRootPath, "uploads", "incidents");
        Directory.CreateDirectory(directory);
        var fileName = $"{Guid.NewGuid():N}{extension}";
        var path = Path.Combine(directory, fileName);

        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 8192, true);
        await file.CopyToAsync(stream, cancellationToken);
        return $"/uploads/incidents/{fileName}";
    }

    private async Task PopulateFiltersAsync(
        string? search = null, IncidentSeverity? severity = null, IncidentStatus? status = null)
    {
        ViewBag.Search = search;
        ViewBag.Severity = severity;
        ViewBag.Status = status;
        ViewBag.Severities = EnumSelectList<IncidentSeverity>();
        ViewBag.Statuses = EnumSelectList<IncidentStatus>();
        ViewBag.Equipment = await EquipmentSelectListAsync();
        ViewBag.Employees = await EmployeeSelectListAsync();
    }

    private async Task<IEnumerable<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> EquipmentSelectListAsync()
    {
        return await _db.Equipment
            .OrderBy(x => x.Code)
            .Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = x.Id.ToString(),
                Text = $"{x.Code} · {x.Name}"
            })
            .ToListAsync();
    }

    private async Task<IEnumerable<Microsoft.AspNetCore.Mvc.Rendering.SelectListItem>> EmployeeSelectListAsync()
    {
        return await _db.Employees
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
