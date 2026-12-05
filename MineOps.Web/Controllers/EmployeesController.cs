using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MineOps.Application.Common;
using MineOps.Domain.Entities;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Web.Controllers;

[Authorize]
public sealed class EmployeesController : BaseController
{
    private const int PageSize = 15;
    private static readonly string[] Departments =
    {
        "Operations", "Production", "Maintenance", "Safety", "Engineering", "Administration"
    };

    private readonly LocalDbContext _db;
    private readonly IValidator<Employee> _validator;

    public EmployeesController(LocalDbContext db, IValidator<Employee> validator)
    {
        _db = db;
        _validator = validator;
    }

    public async Task<IActionResult> Index(
        string? search, string? department, bool? active, int page = 1, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(search, department, active);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(x => x.EmployeeNumber)
            .Skip((Math.Max(1, page) - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        PopulateFilters(search, department, active);
        return View(PagedResult<Employee>.Create(items, total, page, PageSize));
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var employee = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return employee is null ? NotFound() : View(employee);
    }

    [Authorize(Policy = "SupervisorUp")]
    public IActionResult Create()
    {
        PopulateFilters();
        return View(new Employee { HireDate = DateTime.UtcNow.Date, IsActive = true });
    }

    [HttpPost]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Employee model, CancellationToken cancellationToken)
    {
        var validation = await _validator.ValidateAsync(model, cancellationToken);
        AddValidationErrors(validation);

        if (await NumberExistsAsync(model.EmployeeNumber, null, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.EmployeeNumber), "An employee with this number already exists.");
        }

        if (!ModelState.IsValid)
        {
            PopulateFilters();
            return View(model);
        }

        model.Id = Guid.NewGuid();
        _db.Employees.Add(model);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess($"Employee {model.FullName} was created and queued for sync.");
        return RedirectToAction(nameof(Details), new { id = model.Id });
    }

    [Authorize(Policy = "SupervisorUp")]
    public async Task<IActionResult> Edit(Guid id, CancellationToken cancellationToken = default)
    {
        var employee = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (employee is null)
        {
            return NotFound();
        }

        PopulateFilters();
        return View(employee);
    }

    [HttpPost]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(Guid id, Employee model, CancellationToken cancellationToken)
    {
        var employee = await _db.Employees.FindAsync(new object[] { id }, cancellationToken);
        if (employee is null)
        {
            return NotFound();
        }

        var validation = await _validator.ValidateAsync(model, cancellationToken);
        AddValidationErrors(validation);

        if (await NumberExistsAsync(model.EmployeeNumber, id, cancellationToken))
        {
            ModelState.AddModelError(nameof(model.EmployeeNumber), "An employee with this number already exists.");
        }

        if (!ModelState.IsValid)
        {
            PopulateFilters();
            return View(model);
        }

        _db.Entry(employee).OriginalValues[nameof(Employee.RowVersion)] = model.RowVersion ?? Array.Empty<byte>();
        employee.EmployeeNumber = model.EmployeeNumber.Trim();
        employee.FirstName = model.FirstName.Trim();
        employee.LastName = model.LastName.Trim();
        employee.JobTitle = model.JobTitle.Trim();
        employee.Department = model.Department.Trim();
        employee.Email = model.Email;
        employee.Phone = model.Phone;
        employee.HireDate = model.HireDate;
        employee.IsActive = model.IsActive;
        employee.Notes = model.Notes;

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            NotifySuccess($"Employee {employee.FullName} was updated and queued for sync.");
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (DbUpdateConcurrencyException)
        {
            ModelState.AddModelError(string.Empty, "This record was changed by another user. Reload and try again.");
            PopulateFilters();
            return View(model);
        }
    }

    [Authorize(Policy = "SupervisorUp")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken = default)
    {
        var employee = await _db.Employees.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return employee is null ? NotFound() : View(employee);
    }

    [HttpPost]
    [ActionName("Delete")]
    [Authorize(Policy = "SupervisorUp")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(Guid id, CancellationToken cancellationToken)
    {
        var employee = await _db.Employees.FindAsync(new object[] { id }, cancellationToken);
        if (employee is null)
        {
            return NotFound();
        }

        _db.Employees.Remove(employee);
        await _db.SaveChangesAsync(cancellationToken);
        NotifySuccess($"Employee {employee.FullName} was archived and queued for sync.");
        return RedirectToAction(nameof(Index));
    }

    private IQueryable<Employee> BuildQuery(string? search, string? department, bool? active)
    {
        var query = _db.Employees.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                x.EmployeeNumber.Contains(term) || x.FirstName.Contains(term) ||
                x.LastName.Contains(term) || x.JobTitle.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(department))
        {
            query = query.Where(x => x.Department == department);
        }

        if (active.HasValue)
        {
            query = query.Where(x => x.IsActive == active.Value);
        }

        return query;
    }

    private async Task<bool> NumberExistsAsync(string number, Guid? currentId, CancellationToken cancellationToken)
    {
        var normalized = number.Trim();
        return await _db.Employees
            .IgnoreQueryFilters()
            .AnyAsync(x => x.EmployeeNumber.ToLower() == normalized.ToLower() && x.Id != currentId, cancellationToken);
    }

    private void PopulateFilters(string? search = null, string? department = null, bool? active = null)
    {
        ViewBag.Search = search;
        ViewBag.Department = department;
        ViewBag.Active = active;
        ViewBag.Departments = Departments.Select(x => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem { Value = x, Text = x });
    }
}
