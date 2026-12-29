using System.ComponentModel;
using ErpMcp.Data;
using ErpMcp.Domain;
using ErpMcp.Security;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Tools;

/// <summary>Purchase orders raised against suppliers.</summary>
[McpServerToolType]
public sealed class PurchasingTools(ErpDbContext db, IAccessPolicy policy, IErpCallerAccessor callerAccessor)
{
    [McpServerTool(Name = "list_purchase_orders", Title = "List purchase orders", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadPurchaseOrders)]
    [Description(
        "Lists purchase orders, newest first, restricted to the warehouses the caller is scoped to. " +
        "Total cost is included only when the caller may see cost price; otherwise it is null. " +
        "Filter by status with one of Draft, Submitted, Approved, Received or Cancelled.")]
    public async Task<PurchaseOrderListResult> ListPurchaseOrdersAsync(
        [Description("Restrict to one warehouse id. Must be within the caller's scope.")] int? warehouseId = null,
        [Description("Status name: Draft, Submitted, Approved, Received or Cancelled.")] string? status = null,
        [Description("Only orders placed on or after this date (inclusive).")] DateOnly? orderedFrom = null,
        [Description("Only orders placed on or before this date (inclusive).")] DateOnly? orderedTo = null,
        [Description("Free text matched against the supplier name.")] string? supplier = null,
        [Description("Maximum rows to return, 1 to 200. Defaults to 25.")] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var caller = callerAccessor.Caller;
        var scope = policy.WarehouseScopeFor(caller);
        var showCost = policy.IsAllowed(caller, Permission.ReadCostPrice);
        var take = ToolDefaults.Clamp(limit);

        var orders = db.PurchaseOrders.AsNoTracking().Include(o => o.Warehouse).Include(o => o.Lines).AsQueryable();

        if (!scope.All)
        {
            var allowed = scope.WarehouseIds;
            orders = orders.Where(o => allowed.Contains(o.WarehouseId));
        }

        if (warehouseId is not null)
        {
            orders = orders.Where(o => o.WarehouseId == warehouseId);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<PurchaseOrderStatus>(status.Trim(), ignoreCase: true, out var parsed))
            {
                throw new McpException(
                    $"Unknown status '{status}'. Use one of: {string.Join(", ", Enum.GetNames<PurchaseOrderStatus>())}.");
            }

            orders = orders.Where(o => o.Status == parsed);
        }

        if (orderedFrom is not null)
        {
            var from = DateTime.SpecifyKind(orderedFrom.Value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            orders = orders.Where(o => o.OrderedAt >= from);
        }

        if (orderedTo is not null)
        {
            var to = DateTime.SpecifyKind(orderedTo.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
            orders = orders.Where(o => o.OrderedAt < to);
        }

        if (!string.IsNullOrWhiteSpace(supplier))
        {
            var term = supplier.Trim();
            orders = orders.Where(o => EF.Functions.Like(o.SupplierName, $"%{term}%"));
        }

        var total = await orders.CountAsync(cancellationToken);

        var rows = await orders
            .OrderByDescending(o => o.OrderedAt)
            .Take(take)
            .Select(o => new
            {
                o.Id,
                o.Number,
                o.SupplierName,
                o.WarehouseId,
                WarehouseCode = o.Warehouse!.Code,
                o.Status,
                o.OrderedAt,
                o.ExpectedAt,
                LineCount = o.Lines.Count,
                TotalCost = o.Lines.Sum(l => l.Quantity * l.UnitCost),
            })
            .ToListAsync(cancellationToken);

        var summaries = rows
            .Select(o => new PurchaseOrderSummary(
                o.Id, o.Number, o.SupplierName, o.WarehouseId, o.WarehouseCode,
                o.Status.ToString(), o.OrderedAt, o.ExpectedAt, o.LineCount,
                showCost ? o.TotalCost : null))
            .ToList();

        return new PurchaseOrderListResult(summaries, total, total > summaries.Count);
    }
}
