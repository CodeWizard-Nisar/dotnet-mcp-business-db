using ErpMcp.Data;
using ErpMcp.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ErpMcp.Server.Admin;

/// <summary>
/// A small read-mostly REST API for the admin dashboard, under <c>/api/admin</c>.
/// <para>
/// It is deliberately separate from the MCP endpoint: the dashboard is a browser application with
/// paging, filters and charts, and bending MCP tools into that shape would make the model-facing
/// contract worse to serve a UI. What the two do share is everything that matters — the same
/// database, the same policy service, the same audit log — so the dashboard shows the rules the
/// server really enforces rather than a second description of them.
/// </para>
/// <para>
/// Every route requires an Admin API key. Reading an audit trail is itself a privileged act.
/// </para>
/// </summary>
public static class AdminApi
{
    public const string RoutePrefix = "/api/admin";

    /// <summary>Caps a page so a careless or hostile caller cannot ask for the whole table.</summary>
    private const int MaxPageSize = 200;

    public static IEndpointRouteBuilder MapAdminApi(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup(RoutePrefix)
            .RequireAuthorization(AdminApiRegistration.AdminOnlyPolicy)
            .RequireCors(AdminApiRegistration.DashboardCorsPolicy);

        admin.MapGet("/audit", GetAuditAsync);
        admin.MapGet("/audit/filters", GetAuditFiltersAsync);
        admin.MapGet("/permissions", GetPermissions);
        admin.MapGet("/users", GetUsersAsync);
        admin.MapPost("/users/{id:int}/rotate-key", RotateKeyAsync);
        admin.MapGet("/overview", GetOverviewAsync);

        return app;
    }

    // ---------- audit log ----------

    private static async Task<IResult> GetAuditAsync(
        ErpDbContext db,
        [FromQuery] string? username,
        [FromQuery] string? toolName,
        [FromQuery] string? status,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);

        var entries = db.AuditLog.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(username))
        {
            var exact = username.Trim();
            entries = entries.Where(e => e.Username == exact);
        }

        if (!string.IsNullOrWhiteSpace(toolName))
        {
            var exact = toolName.Trim();
            entries = entries.Where(e => e.ToolName == exact);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<AuditStatus>(status.Trim(), ignoreCase: true, out var parsed))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["status"] = [$"Unknown status '{status}'. Use one of: {string.Join(", ", Enum.GetNames<AuditStatus>())}."],
                });
            }

            entries = entries.Where(e => e.Status == parsed);
        }

        if (from is { } fromDate)
        {
            var start = DateTime.SpecifyKind(fromDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            entries = entries.Where(e => e.OccurredAt >= start);
        }

        if (to is { } toDate)
        {
            var end = DateTime.SpecifyKind(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            entries = entries.Where(e => e.OccurredAt < end);
        }

        var total = await entries.CountAsync(cancellationToken);

        var items = await entries
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new AuditEntryView(
                e.Id, e.OccurredAt, e.Username, e.ToolName, e.Status.ToString(),
                e.DurationMs, e.ArgumentsRedacted, e.Detail))
            .ToListAsync(cancellationToken);

        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));

        return Results.Ok(new PagedResult<AuditEntryView>(items, total, page, pageSize, totalPages));
    }

    /// <summary>
    /// The filter values actually present in the log, so the dashboard offers choices that return
    /// something rather than every name the server could ever produce.
    /// </summary>
    private static async Task<IResult> GetAuditFiltersAsync(ErpDbContext db, CancellationToken cancellationToken)
    {
        var usernames = await db.AuditLog.AsNoTracking()
            .Select(e => e.Username).Distinct().OrderBy(u => u).ToListAsync(cancellationToken);

        var toolNames = await db.AuditLog.AsNoTracking()
            .Select(e => e.ToolName).Distinct().OrderBy(t => t).ToListAsync(cancellationToken);

        return Results.Ok(new AuditFilterOptions(
            usernames,
            toolNames,
            [.. Enum.GetNames<AuditStatus>().Order(StringComparer.Ordinal)]));
    }

    // ---------- permission matrix ----------

    private static IResult GetPermissions(PermissionMatrixBuilder builder) =>
        Results.Ok(builder.Build());

    // ---------- users ----------

    private static async Task<IResult> GetUsersAsync(ErpDbContext db, CancellationToken cancellationToken)
    {
        var users = await db.Users.AsNoTracking()
            .Include(u => u.Roles)
            .Include(u => u.WarehouseScopes).ThenInclude(w => w.Warehouse)
            .OrderBy(u => u.Username)
            .ToListAsync(cancellationToken);

        return Results.Ok(users.Select(u => new UserView(
            u.Id,
            u.Username,
            u.DisplayName,
            [.. u.Roles.Select(r => r.Role.ToString()).Order(StringComparer.Ordinal)],
            [.. u.WarehouseScopes.Select(w => w.Warehouse?.Code ?? w.WarehouseId.ToString()).Order(StringComparer.Ordinal)],
            u.IsActive,
            u.CreatedAt,
            u.ApiKeyPrefix)).ToList());
    }

    /// <summary>
    /// Issues a new API key for a user and invalidates the old one. The new key is in the
    /// response and nowhere else: only its hash is stored, so this is the single chance to copy it.
    /// </summary>
    private static async Task<IResult> RotateKeyAsync(
        int id,
        ErpDbContext db,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

        if (user is null)
        {
            return Results.NotFound(new { message = $"No user has id {id}." });
        }

        var key = ApiKey.Generate();
        var (hash, salt, lookupPrefix) = ApiKey.Hash(key);

        user.ApiKeyHash = hash;
        user.ApiKeySalt = salt;
        user.ApiKeyPrefix = lookupPrefix;

        await db.SaveChangesAsync(cancellationToken);

        // Logged as an event, never with the key in it.
        loggerFactory.CreateLogger(typeof(AdminApi)).LogWarning(
            "The API key for {Username} was rotated; the previous key no longer works.", user.Username);

        return Results.Ok(new RotatedKey(user.Id, user.Username, key));
    }

    // ---------- overview ----------

    private static async Task<IResult> GetOverviewAsync(
        ErpDbContext db,
        [FromQuery] int days = 14,
        CancellationToken cancellationToken = default)
    {
        days = Math.Clamp(days, 1, 90);

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var since = DateTime.SpecifyKind(today.AddDays(-(days - 1)).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

        var window = db.AuditLog.AsNoTracking().Where(e => e.OccurredAt >= since);

        var byDay = await window
            .GroupBy(e => e.OccurredAt.Date)
            .Select(g => new
            {
                Date = g.Key,
                Total = g.Count(),
                Denied = g.Count(e => e.Status == AuditStatus.Denied),
            })
            .ToListAsync(cancellationToken);

        var counts = byDay.ToDictionary(d => DateOnly.FromDateTime(d.Date));

        // Every day in the window appears, including the quiet ones: a chart that silently skips
        // empty days makes a gap look like activity.
        var callsPerDay = Enumerable.Range(0, days)
            .Select(offset => today.AddDays(-(days - 1 - offset)))
            .Select(date => counts.TryGetValue(date, out var found)
                ? new DailyCalls(date, found.Total, found.Denied)
                : new DailyCalls(date, 0, 0))
            .ToList();

        var deniedPerRole = await window
            .Where(e => e.Status == AuditStatus.Denied && e.UserId != null)
            .Join(db.UserRoles.AsNoTracking(), e => e.UserId, r => r.UserId, (e, r) => r.Role)
            .GroupBy(role => role)
            .Select(g => new { Role = g.Key, Denied = g.Count() })
            .ToListAsync(cancellationToken);

        // Ordered and taken before the record is constructed: EF cannot translate an ordering
        // that reads a property off a projected type, so the shaping happens last.
        var busiest = await window
            .GroupBy(e => e.ToolName)
            .Select(g => new { ToolName = g.Key, Calls = g.Count() })
            .OrderByDescending(t => t.Calls)
            .ThenBy(t => t.ToolName)
            .Take(5)
            .ToListAsync(cancellationToken);

        var statuses = await window
            .GroupBy(e => e.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        int CountOf(AuditStatus status) => statuses.FirstOrDefault(s => s.Status == status)?.Count ?? 0;

        return Results.Ok(new Overview(
            Days: days,
            TotalCalls: statuses.Sum(s => s.Count),
            DeniedCalls: CountOf(AuditStatus.Denied),
            PreviewCalls: CountOf(AuditStatus.PreviewOnly),
            ErrorCalls: CountOf(AuditStatus.Error),
            CallsPerDay: callsPerDay,
            DeniedPerRole: [.. deniedPerRole
                .Select(d => new DeniedByRole(d.Role.ToString(), d.Denied))
                .OrderByDescending(d => d.Denied)],
            BusiestTools: [.. busiest.Select(t => new ToolUsage(t.ToolName, t.Calls))]));
    }
}
