namespace ErpMcp.Domain;

public class Warehouse
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string City { get; set; } = "";

    public List<StockLevel> StockLevels { get; set; } = [];
}

public class Product
{
    public int Id { get; set; }
    public string Sku { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string Unit { get; set; } = "each";

    /// <summary>What the business pays. Masked unless the caller holds <see cref="Permission.ReadCostPrice"/>.</summary>
    public decimal CostPrice { get; set; }

    public decimal ListPrice { get; set; }
    public bool IsDiscontinued { get; set; }

    public List<StockLevel> StockLevels { get; set; } = [];
}

public class StockLevel
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    public int QuantityOnHand { get; set; }
    public int ReorderLevel { get; set; }
}

public class StockAdjustment
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }

    public int QuantityDelta { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset CreatedAt { get; set; }
    public int CreatedByUserId { get; set; }
    public AppUser? CreatedBy { get; set; }
}

public class PurchaseOrder
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public string SupplierName { get; set; } = "";
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
    public PurchaseOrderStatus Status { get; set; }
    public DateTimeOffset OrderedAt { get; set; }
    public DateTimeOffset? ExpectedAt { get; set; }
    public int CreatedByUserId { get; set; }
    public AppUser? CreatedBy { get; set; }

    public List<PurchaseOrderLine> Lines { get; set; } = [];
}

public class PurchaseOrderLine
{
    public int Id { get; set; }
    public int PurchaseOrderId { get; set; }
    public PurchaseOrder? PurchaseOrder { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    public decimal UnitCost { get; set; }
}

public class SalesOrder
{
    public int Id { get; set; }
    public string Number { get; set; } = "";
    public string CustomerName { get; set; } = "";
    public string Region { get; set; } = "";
    public SalesOrderStatus Status { get; set; }
    public DateTimeOffset OrderedAt { get; set; }

    /// <summary>The sales rep who owns the order. Row-level scope for <see cref="ErpRole.SalesRep"/>.</summary>
    public int SalesRepUserId { get; set; }
    public AppUser? SalesRep { get; set; }

    public List<SalesOrderLine> Lines { get; set; } = [];
}

public class SalesOrderLine
{
    public int Id { get; set; }
    public int SalesOrderId { get; set; }
    public SalesOrder? SalesOrder { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int Quantity { get; set; }
    public decimal UnitPrice { get; set; }
}

public class Department
{
    public int Id { get; set; }
    public string Name { get; set; } = "";

    public List<Employee> Employees { get; set; } = [];
}

public class Employee
{
    public int Id { get; set; }
    public string EmployeeNumber { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";
    public string JobTitle { get; set; } = "";
    public string Email { get; set; } = "";
    public int DepartmentId { get; set; }
    public Department? Department { get; set; }
    public DateOnly HireDate { get; set; }

    /// <summary>Masked unless the caller holds <see cref="Permission.ReadSalary"/>.</summary>
    public decimal AnnualSalary { get; set; }

    public bool IsActive { get; set; } = true;

    public List<LeaveRequest> LeaveRequests { get; set; } = [];

    public string FullName => $"{FirstName} {LastName}";
}

public class LeaveRequest
{
    public int Id { get; set; }
    public int EmployeeId { get; set; }
    public Employee? Employee { get; set; }
    public LeaveType Type { get; set; }
    public LeaveStatus Status { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string Reason { get; set; } = "";
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public int? DecidedByUserId { get; set; }
    public AppUser? DecidedBy { get; set; }
    public string? DecisionNote { get; set; }

    public int DayCount => EndDate.DayNumber - StartDate.DayNumber + 1;
}

/// <summary>A demo user of the MCP server. One API key per user, stored only as a salted hash.</summary>
public class AppUser
{
    public int Id { get; set; }
    public string Username { get; set; } = "";
    public string DisplayName { get; set; } = "";

    /// <summary>Base64 PBKDF2 hash of the API key. The key itself is never stored.</summary>
    public string ApiKeyHash { get; set; } = "";

    /// <summary>Base64 salt used for <see cref="ApiKeyHash"/>.</summary>
    public string ApiKeySalt { get; set; } = "";

    /// <summary>
    /// First 8 characters of the API key, kept in clear so a key can be matched to a user
    /// without hashing against every row.
    /// </summary>
    public string ApiKeyPrefix { get; set; } = "";

    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; }

    public List<UserRoleAssignment> Roles { get; set; } = [];

    /// <summary>Warehouses this user may act on. Empty means "all warehouses".</summary>
    public List<UserWarehouseScope> WarehouseScopes { get; set; } = [];
}

public class UserRoleAssignment
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public ErpRole Role { get; set; }
}

public class UserWarehouseScope
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public AppUser? User { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse? Warehouse { get; set; }
}

/// <summary>One row per tool invocation: who called what, with which (redacted) arguments, and how it ended.</summary>
public class AuditLogEntry
{
    public int Id { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
    public int? UserId { get; set; }
    public AppUser? User { get; set; }
    public string Username { get; set; } = "";
    public string ToolName { get; set; } = "";

    /// <summary>JSON arguments with sensitive values replaced by <c>"***"</c>.</summary>
    public string ArgumentsRedacted { get; set; } = "{}";

    public AuditStatus Status { get; set; }
    public int DurationMs { get; set; }
    public string? Detail { get; set; }
}
