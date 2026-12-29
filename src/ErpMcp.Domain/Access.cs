namespace ErpMcp.Domain;

/// <summary>
/// The authenticated caller behind an MCP request, resolved once per request from the API key
/// (HTTP) or from configuration (stdio) and then used by every tool and policy check.
/// </summary>
/// <param name="UserId">Primary key of the <see cref="AppUser"/>.</param>
/// <param name="Username">Login name, used in the audit log.</param>
/// <param name="DisplayName">Human-readable name.</param>
/// <param name="Roles">Every role the user holds.</param>
/// <param name="WarehouseIds">
/// Warehouses the user is scoped to. Empty means unrestricted; see <see cref="WarehouseScope"/>.
/// </param>
public sealed record ErpCaller(
    int UserId,
    string Username,
    string DisplayName,
    IReadOnlySet<ErpRole> Roles,
    IReadOnlyList<int> WarehouseIds)
{
    /// <summary>A caller for an unauthenticated request. Holds no roles, so no tool is visible.</summary>
    public static ErpCaller Anonymous { get; } =
        new(0, "anonymous", "Anonymous", new HashSet<ErpRole>(), []);

    public bool IsAuthenticated => UserId != 0;

    public bool HasRole(ErpRole role) => Roles.Contains(role);
}

/// <summary>
/// Which warehouses a caller may read or act on. <see cref="All"/> means every warehouse;
/// otherwise only <see cref="WarehouseIds"/>.
/// </summary>
/// <param name="All">True when the caller is not restricted to specific warehouses.</param>
/// <param name="WarehouseIds">The allowed warehouse ids when <paramref name="All"/> is false.</param>
public sealed record WarehouseScope(bool All, IReadOnlyList<int> WarehouseIds)
{
    public static WarehouseScope Unrestricted { get; } = new(true, []);

    public static WarehouseScope Only(IReadOnlyList<int> warehouseIds) => new(false, warehouseIds);

    public bool Allows(int warehouseId) => All || WarehouseIds.Contains(warehouseId);
}

/// <summary>Which sales orders a caller may see: everyone's, or only their own.</summary>
/// <param name="OwnOrdersOnly">True when the caller may only see orders they own.</param>
/// <param name="OwnerUserId">The owning user id when <paramref name="OwnOrdersOnly"/> is true.</param>
public sealed record SalesOrderScope(bool OwnOrdersOnly, int OwnerUserId)
{
    public static SalesOrderScope Unrestricted { get; } = new(false, 0);

    public static SalesOrderScope Own(int userId) => new(true, userId);
}

/// <summary>
/// The single place every access rule lives. Tools never decide for themselves what a caller may
/// see: they ask this service. Swap this implementation to map the permissions onto a client's own
/// ERP roles without touching a single tool.
/// </summary>
public interface IAccessPolicy
{
    /// <summary>Every permission the caller's roles grant.</summary>
    IReadOnlySet<Permission> PermissionsFor(ErpCaller caller);

    /// <summary>Whether the caller holds <paramref name="permission"/>.</summary>
    bool IsAllowed(ErpCaller caller, Permission permission);

    /// <summary>Row-level warehouse restriction for the caller.</summary>
    WarehouseScope WarehouseScopeFor(ErpCaller caller);

    /// <summary>Row-level sales-order restriction for the caller.</summary>
    SalesOrderScope SalesOrderScopeFor(ErpCaller caller);
}

/// <summary>
/// Declares the permission an MCP tool needs. The server reads this from the matched primitive's
/// metadata, so one attribute drives both <c>tools/list</c> filtering and the <c>tools/call</c> check.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public sealed class RequiresPermissionAttribute(Permission permission) : Attribute
{
    public Permission Permission { get; } = permission;
}

/// <summary>
/// Marks a tool as a write: the server requires <c>confirm=true</c> and records the call in the
/// audit log even when it only previews the change.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class WriteToolAttribute : Attribute;

/// <summary>The kinds of row-level limit the policy applies.</summary>
public enum RowScopeKind
{
    /// <summary>Rows are limited to the caller's assigned warehouses.</summary>
    Warehouse = 1,

    /// <summary>Rows are limited to sales orders the caller owns.</summary>
    OwnSalesOrders = 2,
}

/// <summary>
/// Declares that this tool returns rows the policy may narrow, so the permission matrix can say
/// which tools a role's row limits actually bite on. Without it the matrix would report a
/// warehouse limit against an HR tool that reads no warehouse at all: true of the caller, but
/// meaningless about the tool, and a reader cannot tell those apart.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class RowScopedAttribute(RowScopeKind kind) : Attribute
{
    public RowScopeKind Kind { get; } = kind;
}

/// <summary>
/// Declares a field this tool returns as null unless the caller holds <paramref name="permission"/>.
/// <para>
/// The tool still does the masking itself, where the query is; this says so out loud in a form
/// the server can read. The permission matrix is built from these declarations rather than from
/// a list written by hand, so a column that stops being masked cannot quietly keep claiming it is.
/// </para>
/// </summary>
/// <param name="permission">The permission that reveals the field.</param>
/// <param name="field">The field as it appears in the tool's result, for example <c>costPrice</c>.</param>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class MaskedFieldAttribute(Permission permission, string field) : Attribute
{
    public Permission Permission { get; } = permission;

    public string Field { get; } = field;
}
