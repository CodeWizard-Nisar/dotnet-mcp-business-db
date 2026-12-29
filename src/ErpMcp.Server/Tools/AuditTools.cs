using System.ComponentModel;
using ErpMcp.Data;
using ErpMcp.Domain;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Tools;

/// <summary>
/// The audit trail. Only a role holding <see cref="Permission.ReadAuditLog"/> sees this tool at
/// all, so for every other role it does not appear in <c>tools/list</c>.
/// </summary>
[McpServerToolType]
public sealed class AuditTools(ErpDbContext db)
{
    [McpServerTool(Name = "get_audit_log", Title = "Read the audit log", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadAuditLog)]
    [Description(
        "Returns recorded tool calls, newest first: who called what, with which arguments, how it " +
        "ended and how long it took. Every call is recorded, including the ones that were denied " +
        "and this one. Argument values that looked sensitive are stored as '***'.")]
    public async Task<AuditLogResult> GetAuditLogAsync(
        [Description("Only calls made by this username, for example 'sales.rep'.")]
        string? username = null,
        [Description("Only calls of this tool, for example 'list_employees'.")]
        string? toolName = null,
        [Description("Only calls that ended this way: Success, Denied, Error, RateLimited or PreviewOnly.")]
        string? status = null,
        [Description("Only calls at or after this UTC date (yyyy-MM-dd).")]
        DateOnly? occurredFrom = null,
        [Description("Only calls on or before this UTC date (yyyy-MM-dd).")]
        DateOnly? occurredTo = null,
        [Description("Maximum rows to return, 1 to 200. Defaults to 25.")]
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var take = ToolDefaults.Clamp(limit);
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
                throw new McpException(
                    $"Unknown status '{status}'. Use one of: {string.Join(", ", Enum.GetNames<AuditStatus>())}.");
            }

            entries = entries.Where(e => e.Status == parsed);
        }

        if (occurredFrom is { } fromDate)
        {
            var from = DateTime.SpecifyKind(fromDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            entries = entries.Where(e => e.OccurredAt >= from);
        }

        if (occurredTo is { } toDate)
        {
            var to = DateTime.SpecifyKind(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            entries = entries.Where(e => e.OccurredAt < to);
        }

        var total = await entries.CountAsync(cancellationToken);

        var rows = await entries
            .OrderByDescending(e => e.OccurredAt)
            .ThenByDescending(e => e.Id)
            .Take(take)
            .Select(e => new AuditEntrySummary(
                e.Id,
                e.OccurredAt,
                e.Username,
                e.ToolName,
                e.Status.ToString(),
                e.DurationMs,
                e.ArgumentsRedacted,
                e.Detail))
            .ToListAsync(cancellationToken);

        return new AuditLogResult(rows, total, total > rows.Count);
    }
}
