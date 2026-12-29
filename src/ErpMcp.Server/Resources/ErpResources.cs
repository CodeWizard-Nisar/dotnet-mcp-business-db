using System.ComponentModel;
using System.Text.Json;
using ErpMcp.Domain;
using ErpMcp.Security;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Resources;

/// <summary>What <c>erp://whoami</c> returns: who the caller is and what they may do.</summary>
public sealed record WhoAmIResource(
    string Username,
    string DisplayName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    bool AllWarehouses,
    IReadOnlyList<int> WarehouseIds,
    bool OwnSalesOrdersOnly,
    bool CanSeeCostPrice,
    bool CanSeeSalary);

/// <summary>
/// Read-only context a client can fetch before calling any tool: the database's shape, and the
/// caller's own roles and permissions.
/// </summary>
[McpServerResourceType]
public sealed class ErpResources(IAccessPolicy policy, IErpCallerAccessor callerAccessor)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    [McpServerResource(
        UriTemplate = "erp://whoami",
        Name = "whoami",
        Title = "Who am I",
        MimeType = "application/json")]
    [Description(
        "The calling user's roles, permissions and row-level scope. Read this first to find out " +
        "which data will be visible and which fields will come back masked.")]
    public TextResourceContents WhoAmI()
    {
        var caller = callerAccessor.Caller;
        var permissions = policy.PermissionsFor(caller);
        var warehouseScope = policy.WarehouseScopeFor(caller);
        var salesScope = policy.SalesOrderScopeFor(caller);

        var payload = new WhoAmIResource(
            caller.Username,
            caller.DisplayName,
            [.. caller.Roles.Select(r => r.ToString()).Order(StringComparer.Ordinal)],
            [.. permissions.Select(p => p.ToString()).Order(StringComparer.Ordinal)],
            warehouseScope.All,
            warehouseScope.All ? [] : warehouseScope.WarehouseIds,
            salesScope.OwnOrdersOnly,
            permissions.Contains(Permission.ReadCostPrice),
            permissions.Contains(Permission.ReadSalary));

        return new TextResourceContents
        {
            Uri = "erp://whoami",
            MimeType = "application/json",
            Text = JsonSerializer.Serialize(payload, Json),
        };
    }

    [McpServerResource(
        UriTemplate = "erp://schema",
        Name = "schema",
        Title = "Database schema overview",
        MimeType = "text/markdown")]
    [Description(
        "A plain-language overview of the tables behind the tools, the fields that can be masked " +
        "and the row-level rules. Read this to choose the right tool and arguments.")]
    public TextResourceContents Schema() => new()
    {
        Uri = "erp://schema",
        MimeType = "text/markdown",
        Text = SchemaOverview,
    };

    private const string SchemaOverview = """
        # ErpMcp database overview

        A small business database covering inventory, purchasing, sales and HR. Every tool reads
        through a policy layer, so two users asking the same question can get different answers.

        ## Inventory

        - **Warehouses** - `WH1` Karachi Central, `WH2` Lahore Distribution Centre, `WH3` Dubai Export Hub.
        - **Products** - SKU, name, category, unit, list price, cost price, discontinued flag.
          *Cost price is masked unless the caller holds `ReadCostPrice`.*
        - **Stock levels** - one row per product per warehouse: quantity on hand and reorder level.
          A line is "low" when quantity on hand is below the reorder level.

        Tools: `search_products`, `get_stock_levels`.

        ## Purchasing

        - **Purchase orders** - number, supplier, warehouse, status
          (Draft, Submitted, Approved, Received, Cancelled), order and expected dates, line items.
          *Total cost is masked unless the caller holds `ReadCostPrice`.*

        Tools: `list_purchase_orders`.

        ## Sales

        - **Sales orders** - number, customer, region (North, South, East, West, Central), status
          (Pending, Confirmed, Shipped, Delivered, Cancelled), order date, owning sales rep, line items.
          *A sales rep sees only orders they own.*

        Tools: `list_sales_orders`, `get_sales_order`, `get_sales_summary`.

        ## HR

        - **Departments** - Operations, Sales, Finance, Engineering.
        - **Employees** - employee number, name, job title, department, email, hire date, annual salary.
          *Annual salary is masked unless the caller holds `ReadSalary`.*
        - **Leave requests** - employee, type (Annual, Sick, Unpaid, Parental), status
          (Pending, Approved, Rejected, Cancelled), start and end date, reason, decision.

        Tools: `list_employees`, `get_employee`, `list_leave_requests`.

        ## Rules that apply to every tool

        - A tool the caller's roles do not allow is not listed and cannot be called.
        - Warehouse-scoped callers never see data from a warehouse outside their scope, even when
          they name it explicitly.
        - A masked field comes back as `null` with `masked: true`, never as a zero or a blank.
        - Results are capped. Check `totalMatches` and `truncated`, and raise `limit` (up to 200)
          or narrow the filters when more rows are needed.

        Call `erp://whoami` to see which of these apply to you.
        """;
}
