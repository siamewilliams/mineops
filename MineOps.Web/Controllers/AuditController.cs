using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MineOps.Application.Common;
using MineOps.Domain.Entities;
using MineOps.Infrastructure.Persistence;

namespace MineOps.Web.Controllers;

[Authorize(Policy = "SupervisorUp")]
public sealed class AuditController : BaseController
{
    private const int PageSize = 25;

    private readonly LocalDbContext _db;

    public AuditController(LocalDbContext db)
    {
        _db = db;
    }

    public async Task<IActionResult> Index(
        string? search, string? action, string? entityType, DateTime? from, DateTime? to,
        int page = 1, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(search, action, entityType, from, to);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.TimestampUtc)
            .Skip((Math.Max(1, page) - 1) * PageSize)
            .Take(PageSize)
            .ToListAsync(cancellationToken);

        ViewBag.Search = search;
        ViewBag.Action = action;
        ViewBag.EntityType = entityType;
        ViewBag.From = from;
        ViewBag.To = to;
        ViewBag.Actions = new[] { "Create", "Update", "Delete" };
        ViewBag.EntityTypes = await _db.AuditLog
            .AsNoTracking()
            .Select(x => x.EntityType)
            .Distinct()
            .OrderBy(x => x)
            .ToListAsync(cancellationToken);

        return View(PagedResult<AuditLogEntry>.Create(items, total, page, PageSize));
    }

    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken = default)
    {
        var entry = await _db.AuditLog.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        return entry is null ? NotFound() : View(entry);
    }

    private IQueryable<AuditLogEntry> BuildQuery(
        string? search, string? action, string? entityType, DateTime? from, DateTime? to)
    {
        var query = _db.AuditLog.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x =>
                x.UserName != null && x.UserName.Contains(term) ||
                x.EntityId.Contains(term) ||
                x.BeforeJson.Contains(term) ||
                x.AfterJson.Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(x => x.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            query = query.Where(x => x.EntityType == entityType);
        }

        if (from.HasValue)
        {
            query = query.Where(x => x.TimestampUtc >= from.Value.Date);
        }

        if (to.HasValue)
        {
            query = query.Where(x => x.TimestampUtc < to.Value.Date.AddDays(1));
        }

        return query;
    }
}
