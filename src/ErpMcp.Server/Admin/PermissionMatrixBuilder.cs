using ErpMcp.Domain;
using ErpMcp.Server.Startup;

namespace ErpMcp.Server.Admin;

/// <summary>
/// Builds the roles × tools grid the dashboard shows.
/// <para>
/// Every value here is asked of <see cref="IAccessPolicy"/> and of the tools' own attributes.
/// Nothing is written down a second time, so the grid cannot drift from the rules the server
/// actually enforces: if a role loses a permission, the grid says so on the next request without
/// anyone remembering to update it.
/// </para>
/// </summary>
public sealed class PermissionMatrixBuilder(IAccessPolicy policy, ToolPermissions tools)
{
    /// <summary>
    /// A stand-in user holding one role, used to ask the policy what that role can do. The
    /// warehouse ids are arbitrary and present only so a warehouse-scoped role answers as scoped
    /// rather than as unrestricted.
    /// </summary>
    private static ErpCaller Representative(ErpRole role) =>
        new(UserId: -1, Username: $"role:{role}", DisplayName: role.ToString(), new HashSet<ErpRole> { role }, [1]);

    public PermissionMatrix Build()
    {
        var roles = Enum.GetValues<ErpRole>();

        var toolViews = tools.All.Values
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .Select(t => new PermissionToolView(
                t.Name,
                t.Title,
                t.Description,
                t.Required?.ToString(),
                t.IsWrite,
                [.. t.MaskedFields.Select(m => m.Field).Distinct().Order(StringComparer.Ordinal)],
                [.. t.RowScopes.Select(r => r.ToString()).Order(StringComparer.Ordinal)]))
            .ToList();

        var roleViews = new List<PermissionRoleView>();
        var cells = new List<PermissionCell>();

        foreach (var role in roles)
        {
            var caller = Representative(role);

            // Only the limits that bite on a tool this role can actually reach. A warehouse
            // limit is true of an HR manager too, and says nothing, because no HR tool reads a
            // warehouse: reporting it would leave a reader unable to tell the two cases apart.
            var reachableScopes = toolViews
                .Select(t => tools.All[t.Name])
                .Where(d => d.Required is { } required && policy.IsAllowed(caller, required))
                .SelectMany(d => d.RowScopes)
                .Distinct()
                .ToHashSet();

            roleViews.Add(new PermissionRoleView(
                role.ToString(),
                [.. policy.PermissionsFor(caller).Select(p => p.ToString()).Order(StringComparer.Ordinal)],
                DescribeRowScope(caller, reachableScopes)));

            foreach (var tool in toolViews)
            {
                var descriptor = tools.All[tool.Name];

                if (descriptor.Required is not { } required || !policy.IsAllowed(caller, required))
                {
                    cells.Add(new PermissionCell(role.ToString(), tool.Name, "denied", [], null));
                    continue;
                }

                var masked = descriptor.MaskedFields
                    .Where(m => !policy.IsAllowed(caller, m.Permission))
                    .Select(m => m.Field)
                    .Distinct()
                    .Order(StringComparer.Ordinal)
                    .ToList();

                cells.Add(new PermissionCell(
                    role.ToString(),
                    tool.Name,
                    masked.Count == 0 ? "allowed" : "masked",
                    masked,
                    DescribeRowScope(caller, descriptor.RowScopes.ToHashSet())));
            }
        }

        return new PermissionMatrix(roleViews, toolViews, cells);
    }

    /// <summary>
    /// Describes, in plain words, the row limits the policy puts on this caller, counting only
    /// the kinds of limit in <paramref name="applicable"/> — the ones the tool or role in hand is
    /// actually subject to.
    /// </summary>
    private string? DescribeRowScope(ErpCaller caller, IReadOnlySet<RowScopeKind> applicable)
    {
        var limits = new List<string>();

        if (applicable.Contains(RowScopeKind.Warehouse) && !policy.WarehouseScopeFor(caller).All)
        {
            limits.Add("only their assigned warehouses");
        }

        if (applicable.Contains(RowScopeKind.OwnSalesOrders) && policy.SalesOrderScopeFor(caller).OwnOrdersOnly)
        {
            limits.Add("only their own sales orders");
        }

        return limits.Count == 0 ? null : string.Join("; ", limits);
    }
}
