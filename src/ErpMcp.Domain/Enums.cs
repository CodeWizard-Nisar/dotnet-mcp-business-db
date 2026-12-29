namespace ErpMcp.Domain;

/// <summary>Roles a demo user can hold. A user may hold more than one.</summary>
public enum ErpRole
{
    Admin = 1,
    WarehouseManager = 2,
    HrManager = 3,
    SalesRep = 4,
}

/// <summary>
/// The unit of authorisation in this server. Every MCP tool declares the permission it needs and
/// <c>IAccessPolicy</c> decides whether the caller's roles grant it. Keeping tools mapped to
/// permissions (rather than to roles directly) is what lets a client swap in their own role model.
/// </summary>
public enum Permission
{
    ReadProducts = 1,
    ReadCostPrice = 2,
    ReadStock = 3,
    AdjustStock = 4,
    ReadPurchaseOrders = 5,
    CreatePurchaseOrder = 6,
    ReadSalesOrders = 7,
    ReadSalesSummary = 8,
    ReadEmployees = 9,
    ReadSalary = 10,
    ReadLeaveRequests = 11,
    ApproveLeaveRequest = 12,
    ReadAuditLog = 13,
}

public enum PurchaseOrderStatus
{
    Draft = 1,
    Submitted = 2,
    Approved = 3,
    Received = 4,
    Cancelled = 5,
}

public enum SalesOrderStatus
{
    Pending = 1,
    Confirmed = 2,
    Shipped = 3,
    Delivered = 4,
    Cancelled = 5,
}

public enum LeaveType
{
    Annual = 1,
    Sick = 2,
    Unpaid = 3,
    Parental = 4,
}

public enum LeaveStatus
{
    Pending = 1,
    Approved = 2,
    Rejected = 3,
    Cancelled = 4,
}

/// <summary>Outcome recorded in the audit log for a single tool invocation.</summary>
public enum AuditStatus
{
    Success = 1,
    Denied = 2,
    Error = 3,
    RateLimited = 4,
    /// <summary>A write tool was called without <c>confirm=true</c>; nothing changed.</summary>
    PreviewOnly = 5,
}
