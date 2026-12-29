using System.ComponentModel;
using ErpMcp.Data;
using ErpMcp.Domain;
using ErpMcp.Security;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Tools;

/// <summary>Product catalogue and warehouse stock.</summary>
[McpServerToolType]
public sealed class InventoryTools(ErpDbContext db, IAccessPolicy policy, IErpCallerAccessor callerAccessor)
{
    [McpServerTool(Name = "search_products", Title = "Search products", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadProducts)]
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
}
