using System.ComponentModel;
using System.Globalization;
using ErpMcp.Data;
using ErpMcp.Domain;
using ErpMcp.Security;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Tools;

/// <summary>Sales orders and revenue summaries.</summary>
[McpServerToolType]
public sealed class SalesTools(ErpDbContext db, IAccessPolicy policy, IErpCallerAccessor callerAccessor)
{
    [McpServerTool(Name = "list_sales_orders", Title = "List sales orders", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadSalesOrders)]
    [RowScoped(RowScopeKind.OwnSalesOrders)]
    [Description(
        "Lists sales orders, newest first. A sales rep sees only their own orders; the result " +
        "reports this with ownOrdersOnly. Filter by status with one of Pending, Confirmed, " +
        "Shipped, Delivered or Cancelled.")]
    public async Task<SalesOrderListResult> ListSalesOrdersAsync(
        [Description("Free text matched against the customer name.")] string? customer = null,
        [Description("Exact region name: North, South, East, West or Central.")] string? region = null,
        [Description("Status name: Pending, Confirmed, Shipped, Delivered or Cancelled.")] string? status = null,
        [Description("Only orders placed on or after this date (inclusive).")] DateOnly? orderedFrom = null,
        [Description("Only orders placed on or before this date (inclusive).")] DateOnly? orderedTo = null,
        [Description("Maximum rows to return, 1 to 200. Defaults to 25.")] int? limit = null,
        CancellationToken cancellationToken = default)
    {
        var caller = callerAccessor.Caller;
        var scope = policy.SalesOrderScopeFor(caller);
        var take = ToolDefaults.Clamp(limit);

        var orders = ScopedOrders(scope);

        if (!string.IsNullOrWhiteSpace(customer))
        {
            var term = customer.Trim();
            orders = orders.Where(o => EF.Functions.Like(o.CustomerName, $"%{term}%"));
        }

        if (!string.IsNullOrWhiteSpace(region))
        {
            var exact = region.Trim();
            orders = orders.Where(o => o.Region == exact);
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!Enum.TryParse<SalesOrderStatus>(status.Trim(), ignoreCase: true, out var parsed))
            {
                throw new McpException(
                    $"Unknown status '{status}'. Use one of: {string.Join(", ", Enum.GetNames<SalesOrderStatus>())}.");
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

        var total = await orders.CountAsync(cancellationToken);

        var rows = await orders
            .OrderByDescending(o => o.OrderedAt)
            .Take(take)
            .Select(o => new SalesOrderSummary(
                o.Id,
                o.Number,
                o.CustomerName,
                o.Region,
                o.Status.ToString(),
                o.OrderedAt,
                o.SalesRep!.DisplayName,
                o.Lines.Count,
                o.Lines.Sum(l => l.Quantity * l.UnitPrice)))
            .ToListAsync(cancellationToken);

        return new SalesOrderListResult(rows, total, total > rows.Count, scope.OwnOrdersOnly);
    }

    [McpServerTool(Name = "get_sales_order", Title = "Get a sales order", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadSalesOrders)]
    [RowScoped(RowScopeKind.OwnSalesOrders)]
    [Description(
        "Returns one sales order with its line items, by numeric id or by order number such as " +
        "'SO-2026-0042'. A sales rep may only fetch their own orders; asking for someone else's " +
        "reports the same 'not found' as a missing order, so the tool never confirms it exists.")]
    public async Task<SalesOrderDetail> GetSalesOrderAsync(
        [Description("The order's numeric id. Give this or orderNumber.")] int? orderId = null,
        [Description("The order number, for example 'SO-2026-0042'. Give this or orderId.")] string? orderNumber = null,
        CancellationToken cancellationToken = default)
    {
        if (orderId is null && string.IsNullOrWhiteSpace(orderNumber))
        {
            throw new McpException("Give either orderId or orderNumber.");
        }

        var caller = callerAccessor.Caller;
        var scope = policy.SalesOrderScopeFor(caller);

        var orders = ScopedOrders(scope);

        orders = orderId is not null
            ? orders.Where(o => o.Id == orderId)
            : orders.Where(o => o.Number == orderNumber!.Trim());

        var order = await orders
            .Include(o => o.Lines).ThenInclude(l => l.Product)
            .Include(o => o.SalesRep)
            .FirstOrDefaultAsync(cancellationToken);

        if (order is null)
        {
            // Same message whether the order is missing or simply out of scope: a caller must not
            // be able to probe for orders belonging to other reps.
            throw new McpException($"No sales order found for {(orderId is not null ? $"id {orderId}" : $"number '{orderNumber}'")}.");
        }

        var lines = order.Lines
            .Select(l => new SalesOrderLineView(
                l.ProductId, l.Product!.Sku, l.Product.Name, l.Quantity, l.UnitPrice, l.Quantity * l.UnitPrice))
            .ToList();

        return new SalesOrderDetail(
            order.Id,
            order.Number,
            order.CustomerName,
            order.Region,
            order.Status.ToString(),
            order.OrderedAt,
            order.SalesRep!.DisplayName,
            lines,
            lines.Sum(l => l.LineTotal));
    }

    [McpServerTool(Name = "get_sales_summary", Title = "Summarise sales", UseStructuredContent = true)]
    [RequiresPermission(Permission.ReadSalesSummary)]
    [RowScoped(RowScopeKind.OwnSalesOrders)]
    [Description(
        "Totals revenue and order count over a date range, grouped by month, quarter or region. " +
        "Cancelled orders are excluded. A sales rep's summary covers only their own orders.")]
    public async Task<SalesSummaryResult> GetSalesSummaryAsync(
        [Description("Start of the range (inclusive). Defaults to 12 months before 'to'.")] DateOnly? from = null,
        [Description("End of the range (inclusive). Defaults to today.")] DateOnly? to = null,
        [Description("Grouping: 'month', 'quarter' or 'region'. Defaults to 'month'.")] string groupBy = "month",
        [Description("Restrict to one region: North, South, East, West or Central.")] string? region = null,
        CancellationToken cancellationToken = default)
    {
        var grouping = groupBy.Trim().ToLowerInvariant();
        if (grouping is not ("month" or "quarter" or "region"))
        {
            throw new McpException($"Unknown groupBy '{groupBy}'. Use 'month', 'quarter' or 'region'.");
        }

        var toDate = to ?? DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var fromDate = from ?? toDate.AddMonths(-12);

        if (fromDate > toDate)
        {
            throw new McpException("'from' must not be after 'to'.");
        }

        var rangeStart = DateTime.SpecifyKind(fromDate.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);
        var rangeEnd = DateTime.SpecifyKind(toDate.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

        var caller = callerAccessor.Caller;
        var scope = policy.SalesOrderScopeFor(caller);

        var orders = ScopedOrders(scope)
            .Where(o => o.Status != SalesOrderStatus.Cancelled)
            .Where(o => o.OrderedAt >= rangeStart && o.OrderedAt < rangeEnd);

        if (!string.IsNullOrWhiteSpace(region))
        {
            var exact = region.Trim();
            orders = orders.Where(o => o.Region == exact);
        }

        // Project to a flat shape first: grouping by a computed period is done in memory because
        // the expression differs per provider, and a year of demo orders is a few hundred rows.
        var rows = await orders
            .Select(o => new { o.OrderedAt, o.Region, Total = o.Lines.Sum(l => l.Quantity * l.UnitPrice) })
            .ToListAsync(cancellationToken);

        var buckets = grouping switch
        {
            "region" => rows
                .GroupBy(r => r.Region)
                .OrderByDescending(g => g.Sum(r => r.Total))
                .Select(g => new SalesSummaryBucket(g.Key, g.Key, g.Count(), g.Sum(r => r.Total)))
                .ToList(),

            "quarter" => rows
                .GroupBy(r => $"{r.OrderedAt.Year}-Q{(r.OrderedAt.Month - 1) / 3 + 1}")
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new SalesSummaryBucket(g.Key, region, g.Count(), g.Sum(r => r.Total)))
                .ToList(),

            _ => rows
                .GroupBy(r => r.OrderedAt.ToString("yyyy-MM", CultureInfo.InvariantCulture))
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new SalesSummaryBucket(g.Key, region, g.Count(), g.Sum(r => r.Total)))
                .ToList(),
        };

        return new SalesSummaryResult(
            grouping,
            rangeStart,
            rangeEnd.AddTicks(-1),
            buckets,
            rows.Sum(r => r.Total),
            rows.Count,
            scope.OwnOrdersOnly);
    }

    /// <summary>
    /// Every sales query starts here, so the row-level rule cannot be forgotten in one place and
    /// applied in another.
    /// </summary>
    private IQueryable<SalesOrder> ScopedOrders(SalesOrderScope scope)
    {
        var orders = db.SalesOrders.AsNoTracking();
        return scope.OwnOrdersOnly ? orders.Where(o => o.SalesRepUserId == scope.OwnerUserId) : orders;
    }
}
