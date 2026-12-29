namespace ErpMcp.Server.Admin;

// What the dashboard receives. These shapes are the admin API's contract, separate from the MCP
// tool contracts on purpose: the dashboard is a different consumer with different needs, and
// tying the two together would make every UI tweak a change to the model-facing schema.

/// <param name="Page">1-based page number.</param>
/// <param name="TotalPages">At least 1, even when there is nothing to show.</param>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Total,
    int Page,
    int PageSize,
    int TotalPages);

public sealed record AuditEntryView(
    int Id,
    DateTime OccurredAt,
    string Username,
    string ToolName,
    string Status,
    int DurationMs,
    string ArgumentsRedacted,
    string? Detail);

/// <summary>The values the dashboard's filter dropdowns offer, taken from the data itself.</summary>
public sealed record AuditFilterOptions(
    IReadOnlyList<string> Usernames,
    IReadOnlyList<string> ToolNames,
    IReadOnlyList<string> Statuses);

/// <param name="Access">One of <c>allowed</c>, <c>masked</c> or <c>denied</c>.</param>
/// <param name="MaskedFields">Fields this role would receive as null, when access is masked.</param>
/// <param name="RowScope">
/// How this role's rows are narrowed for this tool, in words, or null when it sees every row the
/// tool can return. Set only where the limit applies to what the tool actually reads.
/// </param>
public sealed record PermissionCell(
    string Role,
    string Tool,
    string Access,
    IReadOnlyList<string> MaskedFields,
    string? RowScope);

public sealed record PermissionToolView(
    string Name,
    string? Title,
    string? Description,
    string? RequiredPermission,
    bool IsWrite,
    IReadOnlyList<string> MaskableFields,
    IReadOnlyList<string> RowScopes);

/// <param name="RowScope">
/// How rows are limited for this role, in words, or null when the role sees every row.
/// </param>
public sealed record PermissionRoleView(
    string Role,
    IReadOnlyList<string> Permissions,
    string? RowScope);

public sealed record PermissionMatrix(
    IReadOnlyList<PermissionRoleView> Roles,
    IReadOnlyList<PermissionToolView> Tools,
    IReadOnlyList<PermissionCell> Cells);

public sealed record UserView(
    int Id,
    string Username,
    string DisplayName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Warehouses,
    bool IsActive,
    DateTime CreatedAt,
    string ApiKeyPrefix);

/// <param name="ApiKey">The new key, returned this once and never recoverable again.</param>
public sealed record RotatedKey(int UserId, string Username, string ApiKey);

public sealed record DailyCalls(DateOnly Date, int Total, int Denied);

public sealed record DeniedByRole(string Role, int Denied);

public sealed record ToolUsage(string ToolName, int Calls);

public sealed record Overview(
    int Days,
    int TotalCalls,
    int DeniedCalls,
    int PreviewCalls,
    int ErrorCalls,
    IReadOnlyList<DailyCalls> CallsPerDay,
    IReadOnlyList<DeniedByRole> DeniedPerRole,
    IReadOnlyList<ToolUsage> BusiestTools);
