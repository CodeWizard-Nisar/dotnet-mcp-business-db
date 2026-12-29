using ErpMcp.Domain;

namespace ErpMcp.Security;

/// <summary>
/// The default role-to-permission mapping for the demo. This is the only place the four demo roles
/// are translated into permissions: tools ask <see cref="IAccessPolicy"/> and never inspect roles
/// themselves, so pointing the server at a client's own ERP means replacing this class alone.
/// </summary>
public sealed class AccessPolicy : IAccessPolicy
{
    private static readonly IReadOnlySet<Permission> NoPermissions = new HashSet<Permission>();

    private static readonly IReadOnlyDictionary<ErpRole, IReadOnlySet<Permission>> RolePermissions =
        new Dictionary<ErpRole, IReadOnlySet<Permission>>
        {
            // Admin sees and does everything, including the audit log.
            [ErpRole.Admin] = new HashSet<Permission>(Enum.GetValues<Permission>()),

            // Inventory and purchasing. Cost price is part of a purchase order, so it is readable.
            [ErpRole.WarehouseManager] = new HashSet<Permission>
            {
                Permission.ReadProducts,
                Permission.ReadCostPrice,
                Permission.ReadStock,
                Permission.AdjustStock,
                Permission.ReadPurchaseOrders,
                Permission.CreatePurchaseOrder,
            },

            // People data, salaries included. No inventory or sales.
            [ErpRole.HrManager] = new HashSet<Permission>
            {
                Permission.ReadEmployees,
                Permission.ReadSalary,
                Permission.ReadLeaveRequests,
                Permission.ApproveLeaveRequest,
            },

            // Products and stock availability, but never cost price, and only their own orders.
            [ErpRole.SalesRep] = new HashSet<Permission>
            {
                Permission.ReadProducts,
                Permission.ReadStock,
                Permission.ReadSalesOrders,
                Permission.ReadSalesSummary,
            },
        };

    /// <summary>Every permission granted by <paramref name="role"/>. Used to render the role matrix.</summary>
    public static IReadOnlySet<Permission> PermissionsForRole(ErpRole role) =>
        RolePermissions.TryGetValue(role, out var permissions) ? permissions : NoPermissions;

    public IReadOnlySet<Permission> PermissionsFor(ErpCaller caller)
    {
        if (!caller.IsAuthenticated || caller.Roles.Count == 0)
        {
            return NoPermissions;
        }

        var granted = new HashSet<Permission>();
        foreach (var role in caller.Roles)
        {
            granted.UnionWith(PermissionsForRole(role));
        }

        return granted;
    }

    public bool IsAllowed(ErpCaller caller, Permission permission)
    {
        if (!caller.IsAuthenticated)
        {
            return false;
        }

        foreach (var role in caller.Roles)
        {
            if (PermissionsForRole(role).Contains(permission))
            {
                return true;
            }
        }

        return false;
    }

    public WarehouseScope WarehouseScopeFor(ErpCaller caller)
    {
        // Admin is never warehouse-restricted, whatever is stored against the user.
        if (caller.HasRole(ErpRole.Admin) || caller.WarehouseIds.Count == 0)
        {
            return WarehouseScope.Unrestricted;
        }

        return WarehouseScope.Only(caller.WarehouseIds);
    }

    public SalesOrderScope SalesOrderScopeFor(ErpCaller caller) =>
        caller.HasRole(ErpRole.SalesRep) && !caller.HasRole(ErpRole.Admin)
            ? SalesOrderScope.Own(caller.UserId)
            : SalesOrderScope.Unrestricted;
}
