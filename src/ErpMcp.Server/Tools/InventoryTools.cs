using System.ComponentModel;
using ErpMcp.Data;
using ErpMcp.Domain;
using ErpMcp.Security;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Tools;

/// <summary>Product catalogue and warehouse stock.</summary>
[McpServerToolType]
public sealed class InventoryTools(ErpDbContext db, IAccessPolicy policy, IErpCallerAccessor callerAccessor)
{
    [McpServerTool(Name = "search_products", Title = "Search products", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadProducts)]
    [MaskedField(Permission.ReadCostPrice, "costPrice")]
    [Description(
        "Searches the product catalogue by name, SKU or category. Returns list price always, and " +
        "cost price only when the caller's role allows it; when it does not, costPrice is null and " +
        "masked is true. Use this to find a product id before calling get_stock_levels.")]
    public async Task<ProductSearchResult> SearchProductsAsync(
        [Description("Free text matched against product name and SKU. Omit to list everything.")]
        string? query = null,
        [Description("Exact category name, for example 'Power Tools'.")]
        string? category = null,
        [Description("Include discontinued products. Defaults to false.")]
        bool includeDiscontinued = false,
        [Description("Maximum rows to return, 1 to 200. Defaults to 25.")]
        int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var caller = callerAccessor.Caller;
        var showCost = policy.IsAllowed(caller, Permission.ReadCostPrice);
        var take = ToolDefaults.Clamp(limit);

        var products = db.Products.AsNoTracking();

        if (!includeDiscontinued)
        {
            products = products.Where(p => !p.IsDiscontinued);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var term = query.Trim();
            products = products.Where(p => EF.Functions.Like(p.Name, $"%{term}%") || EF.Functions.Like(p.Sku, $"%{term}%"));
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            var exact = category.Trim();
            products = products.Where(p => p.Category == exact);
        }

        var total = await products.CountAsync(cancellationToken);

        var rows = await products
            .OrderBy(p => p.Name)
            .Take(take)
            .Select(p => new { p.Id, p.Sku, p.Name, p.Category, p.Unit, p.ListPrice, p.CostPrice, p.IsDiscontinued })
            .ToListAsync(cancellationToken);

        var summaries = rows
            .Select(p => new ProductSummary(
                p.Id, p.Sku, p.Name, p.Category, p.Unit, p.ListPrice,
                showCost ? p.CostPrice : null, p.IsDiscontinued, Masked: !showCost))
            .ToList();

        return new ProductSearchResult(summaries, total, total > summaries.Count);
    }

    [McpServerTool(Name = "get_stock_levels", Title = "Get stock levels", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadStock)]
    [RowScoped(RowScopeKind.Warehouse)]
    [Description(
        "Returns stock on hand per product and warehouse, with the reorder level and whether the " +
        "line is below it. Only warehouses the caller is scoped to are included; the scoped " +
        "warehouse ids are reported in the result. Use lowStockOnly to answer 'what is running low'.")]
    public async Task<StockLevelsResult> GetStockLevelsAsync(
        [Description("Restrict to one product id.")] int? productId = null,
        [Description("Restrict to one warehouse id. Must be within the caller's scope.")] int? warehouseId = null,
        [Description("Restrict to one warehouse code, for example 'WH2'.")] string? warehouseCode = null,
        [Description("Only lines where quantity on hand is below the reorder level. Defaults to false.")]
        bool lowStockOnly = false,
        [Description("Maximum rows to return, 1 to 200. Defaults to 25.")] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var caller = callerAccessor.Caller;
        var scope = policy.WarehouseScopeFor(caller);
        var take = ToolDefaults.Clamp(limit);

        var stock = db.StockLevels.AsNoTracking().Include(s => s.Product).Include(s => s.Warehouse).AsQueryable();

        // Row-level rule: a scoped caller never sees a warehouse outside their scope, whatever
        // they ask for.
        if (!scope.All)
        {
            var allowed = scope.WarehouseIds;
            stock = stock.Where(s => allowed.Contains(s.WarehouseId));
        }

        if (productId is not null)
        {
            stock = stock.Where(s => s.ProductId == productId);
        }

        if (warehouseId is not null)
        {
            stock = stock.Where(s => s.WarehouseId == warehouseId);
        }

        if (!string.IsNullOrWhiteSpace(warehouseCode))
        {
            var code = warehouseCode.Trim();
            stock = stock.Where(s => s.Warehouse!.Code == code);
        }

        if (lowStockOnly)
        {
            stock = stock.Where(s => s.QuantityOnHand < s.ReorderLevel);
        }

        var total = await stock.CountAsync(cancellationToken);

        var rows = await stock
            .OrderBy(s => s.QuantityOnHand - s.ReorderLevel)
            .ThenBy(s => s.Product!.Name)
            .Take(take)
            .Select(s => new StockLine(
                s.ProductId,
                s.Product!.Sku,
                s.Product.Name,
                s.WarehouseId,
                s.Warehouse!.Code,
                s.Warehouse.Name,
                s.QuantityOnHand,
                s.ReorderLevel,
                s.QuantityOnHand < s.ReorderLevel))
            .ToListAsync(cancellationToken);

        return new StockLevelsResult(rows, total, total > rows.Count, scope.All ? [] : scope.WarehouseIds);
    }

    [McpServerTool(Name = "adjust_stock", Title = "Adjust stock on hand", UseStructuredContent = true)]
    [RequiresPermission(Permission.AdjustStock)]
    [RowScoped(RowScopeKind.Warehouse)]
    [WriteTool]
    [Description(
        "Changes the quantity on hand for one product in one warehouse, up or down, and records " +
        "who did it and why. Call it first without confirm to see the resulting quantity; nothing " +
        "is changed until you call it again with confirm set to true. The reason is required and " +
        "is stored with the adjustment.")]
    public async Task<StockAdjustmentResult> AdjustStockAsync(
        [Description("The product to adjust, as returned by search_products.")]
        int productId,
        [Description("The warehouse code, for example 'WH1'.")]
        string warehouseCode,
        [Description("How much to add; use a negative number to remove. Cannot be zero.")]
        int quantityDelta,
        [Description("Why the stock is being adjusted, for example 'Breakage during handling'.")]
        string reason,
        [Description("Set to true to apply the change. Omit or false to preview it.")]
        bool confirm = false,
        CancellationToken cancellationToken = default)
    {
        if (quantityDelta == 0)
        {
            throw new McpException("quantityDelta cannot be zero: an adjustment of nothing is not a change.");
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            throw new McpException("A reason is required so the adjustment can be explained later.");
        }

        var caller = callerAccessor.Caller;
        var scope = policy.WarehouseScopeFor(caller);
        var code = warehouseCode.Trim();

        var warehouse = await db.Warehouses
            .FirstOrDefaultAsync(w => w.Code == code, cancellationToken)
            ?? throw new McpException($"No warehouse has the code '{warehouseCode}'.");

        if (!scope.Allows(warehouse.Id))
        {
            // Same wording as an unknown warehouse: a caller must not be able to map the
            // warehouses that exist by watching which codes give a different error.
            throw new McpException($"No warehouse has the code '{warehouseCode}'.");
        }

        var stock = await db.StockLevels
            .Include(s => s.Product)
            .FirstOrDefaultAsync(s => s.ProductId == productId && s.WarehouseId == warehouse.Id, cancellationToken)
            ?? throw new McpException($"Product {productId} is not stocked in warehouse {code}.");

        var before = stock.QuantityOnHand;
        var after = before + quantityDelta;

        if (after < 0)
        {
            throw new McpException(
                $"That would leave {after} units of {stock.Product!.Sku} in {code}. " +
                $"Stock cannot go below zero; the most you can remove is {before}.");
        }

        stock.QuantityOnHand = after;

        db.StockAdjustments.Add(new StockAdjustment
        {
            ProductId = productId,
            WarehouseId = warehouse.Id,
            QuantityDelta = quantityDelta,
            Reason = reason.Trim(),
            CreatedAt = DateTime.UtcNow,
            CreatedByUserId = caller.UserId,
        });

        // Saved either way. When confirm was not passed, the surrounding transaction is rolled
        // back by WriteGuard, so this run exists only to produce an accurate preview.
        await db.SaveChangesAsync(cancellationToken);

        var verb = confirm ? "Adjusted" : "Would adjust";
        var direction = quantityDelta > 0 ? $"+{quantityDelta}" : quantityDelta.ToString();

        return new StockAdjustmentResult(
            Applied: confirm,
            Summary: $"{verb} {stock.Product!.Sku} in {code} by {direction}, from {before} to {after}.",
            ProductId: productId,
            Sku: stock.Product.Sku,
            ProductName: stock.Product.Name,
            WarehouseCode: code,
            QuantityBefore: before,
            QuantityDelta: quantityDelta,
            QuantityAfter: after,
            ReorderLevel: stock.ReorderLevel,
            IsBelowReorderLevel: after < stock.ReorderLevel,
            Reason: reason.Trim());
    }
}
