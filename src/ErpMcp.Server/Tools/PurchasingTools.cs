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
    [RowScoped(RowScopeKind.Warehouse)]
    [MaskedField(Permission.ReadCostPrice, "totalCost")]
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

    [McpServerTool(Name = "create_purchase_order", Title = "Create a draft purchase order", UseStructuredContent = true)]
    [RequiresPermission(Permission.CreatePurchaseOrder)]
    [RowScoped(RowScopeKind.Warehouse)]
    [MaskedField(Permission.ReadCostPrice, "unitCost")]
    [MaskedField(Permission.ReadCostPrice, "lineTotal")]
    [MaskedField(Permission.ReadCostPrice, "totalCost")]
    [WriteTool]
    [Description(
        "Creates a purchase order in Draft status for one supplier and one warehouse. Call it " +
        "first without confirm to see the lines and the total; nothing is created until you call " +
        "it again with confirm set to true. The order is always a draft: this tool never places " +
        "an order with a supplier.")]
    public async Task<PurchaseOrderDraftResult> CreatePurchaseOrderAsync(
        [Description("The supplier to order from.")]
        string supplierName,
        [Description("The warehouse code the goods are for, for example 'WH1'.")]
        string warehouseCode,
        [Description("The lines to order, each a product id and a quantity. At least one is required.")]
        PurchaseOrderLineInput[] lines,
        [Description("When the goods are expected, as yyyy-MM-dd. Optional.")]
        DateOnly? expectedAt = null,
        [Description("Set to true to create the order. Omit or false to preview it.")]
        bool confirm = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(supplierName))
        {
            throw new McpException("A supplier name is required.");
        }

        if (lines is null || lines.Length == 0)
        {
            throw new McpException("At least one line is required: a purchase order with no lines orders nothing.");
        }

        var caller = callerAccessor.Caller;
        var scope = policy.WarehouseScopeFor(caller);
        var code = warehouseCode.Trim();

        var warehouse = await db.Warehouses
            .FirstOrDefaultAsync(w => w.Code == code, cancellationToken)
            ?? throw new McpException($"No warehouse has the code '{warehouseCode}'.");

        if (!scope.Allows(warehouse.Id))
        {
            throw new McpException($"No warehouse has the code '{warehouseCode}'.");
        }

        foreach (var line in lines)
        {
            if (line.Quantity <= 0)
            {
                throw new McpException($"Line for product {line.ProductId} has quantity {line.Quantity}; it must be at least 1.");
            }
        }

        var duplicates = lines.GroupBy(l => l.ProductId).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (duplicates.Count > 0)
        {
            throw new McpException(
                $"Product {string.Join(", ", duplicates)} appears on more than one line. " +
                "Combine the quantities into a single line instead.");
        }

        var productIds = lines.Select(l => l.ProductId).ToList();
        var products = await db.Products
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var missing = productIds.Where(id => !products.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            throw new McpException($"No product exists with id {string.Join(", ", missing)}.");
        }

        var discontinued = lines
            .Where(l => products[l.ProductId].IsDiscontinued)
            .Select(l => products[l.ProductId].Sku)
            .ToList();
        if (discontinued.Count > 0)
        {
            throw new McpException($"Cannot order discontinued products: {string.Join(", ", discontinued)}.");
        }

        var order = new PurchaseOrder
        {
            Number = await NextOrderNumberAsync(cancellationToken),
            SupplierName = supplierName.Trim(),
            WarehouseId = warehouse.Id,
            Status = PurchaseOrderStatus.Draft,
            OrderedAt = DateTime.UtcNow,
            ExpectedAt = expectedAt is { } due
                ? DateTime.SpecifyKind(due.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc)
                : null,
            CreatedByUserId = caller.UserId,
            Lines = [.. lines.Select(l => new PurchaseOrderLine
            {
                ProductId = l.ProductId,
                Quantity = l.Quantity,
                UnitCost = products[l.ProductId].CostPrice,
            })],
        };

        db.PurchaseOrders.Add(order);
        await db.SaveChangesAsync(cancellationToken);

        var showCost = policy.IsAllowed(caller, Permission.ReadCostPrice);
        var total = order.Lines.Sum(l => l.Quantity * l.UnitCost);

        var drafted = order.Lines
            .Select(l => new PurchaseOrderLineDraft(
                l.ProductId,
                products[l.ProductId].Sku,
                products[l.ProductId].Name,
                l.Quantity,
                showCost ? l.UnitCost : null,
                showCost ? l.Quantity * l.UnitCost : null))
            .ToList();

        var verb = confirm ? "Created" : "Would create";
        var money = showCost ? $" totalling {total:N2}" : "";

        return new PurchaseOrderDraftResult(
            Applied: confirm,
            Summary: $"{verb} a draft purchase order for {order.SupplierName} into {code} with {drafted.Count} line(s){money}.",
            // The number is only meaningful once the order survives: a preview is rolled back and
            // the next real order will take this number instead.
            Number: confirm ? order.Number : null,
            SupplierName: order.SupplierName,
            WarehouseCode: code,
            Status: order.Status.ToString(),
            Lines: drafted,
            TotalCost: showCost ? total : null);
    }

    /// <summary>
    /// Allocates the next PO number. Taken inside the write transaction, so a preview that is
    /// rolled back does not consume one.
    /// </summary>
    private async Task<string> NextOrderNumberAsync(CancellationToken cancellationToken)
    {
        var year = DateTime.UtcNow.Year;
        var prefix = $"PO-{year}-";

        var lastNumber = await db.PurchaseOrders
            .Where(o => o.Number.StartsWith(prefix))
            .OrderByDescending(o => o.Number)
            .Select(o => o.Number)
            .FirstOrDefaultAsync(cancellationToken);

        var next = lastNumber is not null && int.TryParse(lastNumber[prefix.Length..], out var parsed)
            ? parsed + 1
            : 1;

        return $"{prefix}{next:0000}";
    }
}

/// <param name="ProductId">The product to order, as returned by search_products.</param>
/// <param name="Quantity">How many units to order. Must be at least 1.</param>
public sealed record PurchaseOrderLineInput(int ProductId, int Quantity);
