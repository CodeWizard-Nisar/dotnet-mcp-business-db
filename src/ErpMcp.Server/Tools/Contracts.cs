using System.ComponentModel;

namespace ErpMcp.Server.Tools;

// These records are the tool results. They are serialised into the MCP structured content, and
// their shapes become the tools' output schemas, so every field name here is part of the server's
// public contract. Masked fields are nullable on purpose: null means "you may not see this",
// which a model reads correctly, where a zero or an empty string would be a lie.

/// <param name="Masked">True when a field was withheld because the caller's role does not allow it.</param>
public sealed record ProductSummary(
    int Id,
    string Sku,
    string Name,
    string Category,
    string Unit,
    decimal ListPrice,
    [property: Description("Null when the caller may not see cost price.")] decimal? CostPrice,
    bool IsDiscontinued,
    bool Masked);

public sealed record ProductSearchResult(
    IReadOnlyList<ProductSummary> Products,
    int TotalMatches,
    [property: Description("True when TotalMatches exceeds the rows returned.")] bool Truncated);

public sealed record StockLine(
    int ProductId,
    string Sku,
    string ProductName,
    int WarehouseId,
    string WarehouseCode,
    string WarehouseName,
    int QuantityOnHand,
    int ReorderLevel,
    bool IsBelowReorderLevel);

public sealed record StockLevelsResult(
    IReadOnlyList<StockLine> Stock,
    int TotalMatches,
    bool Truncated,
    [property: Description("Warehouse ids the caller is scoped to; empty means every warehouse.")]
    IReadOnlyList<int> ScopedWarehouseIds);

public sealed record PurchaseOrderLineView(int ProductId, string Sku, string ProductName, int Quantity, decimal? UnitCost);

public sealed record PurchaseOrderSummary(
    int Id,
    string Number,
    string SupplierName,
    int WarehouseId,
    string WarehouseCode,
    string Status,
    DateTime OrderedAt,
    DateTime? ExpectedAt,
    int LineCount,
    decimal? TotalCost);

public sealed record PurchaseOrderListResult(IReadOnlyList<PurchaseOrderSummary> PurchaseOrders, int TotalMatches, bool Truncated);

public sealed record SalesOrderLineView(int ProductId, string Sku, string ProductName, int Quantity, decimal UnitPrice, decimal LineTotal);

public sealed record SalesOrderSummary(
    int Id,
    string Number,
    string CustomerName,
    string Region,
    string Status,
    DateTime OrderedAt,
    string SalesRep,
    int LineCount,
    decimal Total);

public sealed record SalesOrderListResult(
    IReadOnlyList<SalesOrderSummary> SalesOrders,
    int TotalMatches,
    bool Truncated,
    [property: Description("True when the caller may only see their own orders.")] bool OwnOrdersOnly);

public sealed record SalesOrderDetail(
    int Id,
    string Number,
    string CustomerName,
    string Region,
    string Status,
    DateTime OrderedAt,
    string SalesRep,
    IReadOnlyList<SalesOrderLineView> Lines,
    decimal Total);

public sealed record SalesSummaryBucket(string Period, string? Region, int OrderCount, decimal Revenue);

public sealed record SalesSummaryResult(
    string GroupBy,
    DateTime From,
    DateTime To,
    IReadOnlyList<SalesSummaryBucket> Buckets,
    decimal TotalRevenue,
    int TotalOrders,
    bool OwnOrdersOnly);

public sealed record EmployeeSummary(
    int Id,
    string EmployeeNumber,
    string FullName,
    string JobTitle,
    string Department,
    string Email,
    DateOnly HireDate,
    bool IsActive,
    [property: Description("Null when the caller may not see salaries.")] decimal? AnnualSalary,
    bool Masked);

public sealed record EmployeeListResult(IReadOnlyList<EmployeeSummary> Employees, int TotalMatches, bool Truncated);

public sealed record LeaveRequestSummary(
    int Id,
    int EmployeeId,
    string EmployeeName,
    string Department,
    string Type,
    string Status,
    DateOnly StartDate,
    DateOnly EndDate,
    int DayCount,
    string Reason,
    DateTime RequestedAt,
    DateTime? DecidedAt,
    string? DecisionNote);

public sealed record LeaveRequestListResult(IReadOnlyList<LeaveRequestSummary> LeaveRequests, int TotalMatches, bool Truncated);

/// <param name="ArgumentsRedacted">
/// The arguments as they were stored: names kept, sensitive values replaced by <c>"***"</c>.
/// </param>
public sealed record AuditEntrySummary(
    int Id,
    DateTime OccurredAt,
    string Username,
    string ToolName,
    string Status,
    int DurationMs,
    string ArgumentsRedacted,
    [property: Description("Why a call was denied or failed. Null for a successful call.")] string? Detail);

public sealed record AuditLogResult(
    IReadOnlyList<AuditEntrySummary> Entries,
    int TotalMatches,
    [property: Description("True when TotalMatches exceeds the rows returned.")] bool Truncated);

// Write-tool results. Every one carries Applied, so a model can tell a preview from a change
// without parsing prose, and Summary, so it has one sentence it can show a person before they
// decide. A preview is produced by genuinely performing the work inside a transaction that is
// then rolled back, which is why the numbers in it are real rather than estimated.

/// <param name="Applied">False when this was a preview and nothing was changed.</param>
/// <param name="Summary">One sentence describing what did change, or what would.</param>
public sealed record StockAdjustmentResult(
    bool Applied,
    string Summary,
    int ProductId,
    string Sku,
    string ProductName,
    string WarehouseCode,
    int QuantityBefore,
    int QuantityDelta,
    int QuantityAfter,
    int ReorderLevel,
    [property: Description("True when the resulting quantity is below the reorder level.")] bool IsBelowReorderLevel,
    string Reason);

public sealed record PurchaseOrderLineDraft(
    int ProductId,
    string Sku,
    string ProductName,
    int Quantity,
    [property: Description("Null when the caller may not see cost price.")] decimal? UnitCost,
    [property: Description("Null when the caller may not see cost price.")] decimal? LineTotal);

public sealed record PurchaseOrderDraftResult(
    bool Applied,
    string Summary,
    [property: Description("Null on a preview: the number is assigned when the order is created.")] string? Number,
    string SupplierName,
    string WarehouseCode,
    string Status,
    IReadOnlyList<PurchaseOrderLineDraft> Lines,
    [property: Description("Null when the caller may not see cost price.")] decimal? TotalCost);

public sealed record LeaveDecisionResult(
    bool Applied,
    string Summary,
    int LeaveRequestId,
    string EmployeeName,
    string LeaveType,
    DateOnly StartDate,
    DateOnly EndDate,
    int DayCount,
    string StatusBefore,
    string StatusAfter,
    string? DecisionNote);
