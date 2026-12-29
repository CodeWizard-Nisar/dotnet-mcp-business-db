using ErpMcp.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ErpMcp.Data;

public class ErpDbContext(DbContextOptions<ErpDbContext> options) : DbContext(options)
{
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockLevel> StockLevels => Set<StockLevel>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<SalesOrder> SalesOrders => Set<SalesOrder>();
    public DbSet<SalesOrderLine> SalesOrderLines => Set<SalesOrderLine>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<LeaveRequest> LeaveRequests => Set<LeaveRequest>();
    public DbSet<AppUser> Users => Set<AppUser>();
    public DbSet<UserRoleAssignment> UserRoles => Set<UserRoleAssignment>();
    public DbSet<UserWarehouseScope> UserWarehouseScopes => Set<UserWarehouseScope>();
    public DbSet<AuditLogEntry> AuditLog => Set<AuditLogEntry>();

    /// <summary>
    /// Every timestamp in this database is UTC. SQLite and SQL Server both read a stored value
    /// back with <see cref="DateTimeKind.Unspecified"/>, so this converter restamps it as UTC and
    /// normalises anything written as local time.
    /// </summary>
    private static readonly ValueConverter<DateTime, DateTime> UtcConverter = new(
        value => value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static readonly ValueConverter<DateTime?, DateTime?> NullableUtcConverter = new(
        value => value == null
            ? null
            : value.Value.Kind == DateTimeKind.Local
                ? value.Value.ToUniversalTime()
                : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc),
        value => value == null ? null : DateTime.SpecifyKind(value.Value, DateTimeKind.Utc));

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Money. SQLite has no decimal type; EF maps decimal to TEXT there, which sorts and
        // compares correctly for our fixed scale. SQL Server gets an explicit column type.
        const string money = "decimal(18,2)";

        b.Entity<Warehouse>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(16).IsRequired();
            e.Property(x => x.Name).HasMaxLength(128).IsRequired();
            e.Property(x => x.City).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.Code).IsUnique();
        });

        b.Entity<Product>(e =>
        {
            e.Property(x => x.Sku).HasMaxLength(32).IsRequired();
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Category).HasMaxLength(64).IsRequired();
            e.Property(x => x.Unit).HasMaxLength(16).IsRequired();
            e.Property(x => x.CostPrice).HasColumnType(money);
            e.Property(x => x.ListPrice).HasColumnType(money);
            e.HasIndex(x => x.Sku).IsUnique();
            e.HasIndex(x => x.Category);
            e.HasIndex(x => x.Name);
        });

        b.Entity<StockLevel>(e =>
        {
            e.HasOne(x => x.Product).WithMany(x => x!.StockLevels)
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Warehouse).WithMany(x => x!.StockLevels)
                .HasForeignKey(x => x.WarehouseId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ProductId, x.WarehouseId }).IsUnique();
        });

        b.Entity<StockAdjustment>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(256).IsRequired();
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.CreatedAt);
        });

        b.Entity<PurchaseOrder>(e =>
        {
            e.Property(x => x.Number).HasMaxLength(32).IsRequired();
            e.Property(x => x.SupplierName).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.WarehouseId);
            e.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId)
                .OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.CreatedBy).WithMany().HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<PurchaseOrderLine>(e =>
        {
            e.Property(x => x.UnitCost).HasColumnType(money);
            e.HasOne(x => x.PurchaseOrder).WithMany(x => x!.Lines)
                .HasForeignKey(x => x.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SalesOrder>(e =>
        {
            e.Property(x => x.Number).HasMaxLength(32).IsRequired();
            e.Property(x => x.CustomerName).HasMaxLength(128).IsRequired();
            e.Property(x => x.Region).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.Number).IsUnique();
            e.HasIndex(x => x.SalesRepUserId);
            e.HasIndex(x => x.OrderedAt);
            e.HasOne(x => x.SalesRep).WithMany().HasForeignKey(x => x.SalesRepUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<SalesOrderLine>(e =>
        {
            e.Property(x => x.UnitPrice).HasColumnType(money);
            e.HasOne(x => x.SalesOrder).WithMany(x => x!.Lines)
                .HasForeignKey(x => x.SalesOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Department>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(64).IsRequired();
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<Employee>(e =>
        {
            e.Property(x => x.EmployeeNumber).HasMaxLength(16).IsRequired();
            e.Property(x => x.FirstName).HasMaxLength(64).IsRequired();
            e.Property(x => x.LastName).HasMaxLength(64).IsRequired();
            e.Property(x => x.JobTitle).HasMaxLength(96).IsRequired();
            e.Property(x => x.Email).HasMaxLength(160).IsRequired();
            e.Property(x => x.AnnualSalary).HasColumnType(money);
            e.HasIndex(x => x.EmployeeNumber).IsUnique();
            e.Ignore(x => x.FullName);
            e.HasOne(x => x.Department).WithMany(x => x!.Employees)
                .HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<LeaveRequest>(e =>
        {
            e.Property(x => x.Reason).HasMaxLength(256).IsRequired();
            e.Property(x => x.DecisionNote).HasMaxLength(256);
            e.Ignore(x => x.DayCount);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.StartDate);
            e.HasOne(x => x.Employee).WithMany(x => x!.LeaveRequests)
                .HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.DecidedBy).WithMany().HasForeignKey(x => x.DecidedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<AppUser>(e =>
        {
            e.Property(x => x.Username).HasMaxLength(64).IsRequired();
            e.Property(x => x.DisplayName).HasMaxLength(128).IsRequired();
            e.Property(x => x.ApiKeyHash).HasMaxLength(128).IsRequired();
            e.Property(x => x.ApiKeySalt).HasMaxLength(64).IsRequired();
            e.Property(x => x.ApiKeyPrefix).HasMaxLength(16).IsRequired();
            e.HasIndex(x => x.Username).IsUnique();
            e.HasIndex(x => x.ApiKeyPrefix);
        });

        b.Entity<UserRoleAssignment>(e =>
        {
            e.HasOne(x => x.User).WithMany(x => x!.Roles)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.Role }).IsUnique();
        });

        b.Entity<UserWarehouseScope>(e =>
        {
            e.HasOne(x => x.User).WithMany(x => x!.WarehouseScopes)
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Warehouse).WithMany().HasForeignKey(x => x.WarehouseId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.WarehouseId }).IsUnique();
        });

        b.Entity<AuditLogEntry>(e =>
        {
            e.Property(x => x.Username).HasMaxLength(64).IsRequired();
            e.Property(x => x.ToolName).HasMaxLength(64).IsRequired();
            e.Property(x => x.ArgumentsRedacted).HasMaxLength(4000).IsRequired();
            e.Property(x => x.Detail).HasMaxLength(1000);
            e.HasIndex(x => x.OccurredAt);
            e.HasIndex(x => x.ToolName);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        // Applied last so it catches every DateTime property, however it was configured above.
        foreach (var property in b.Model.GetEntityTypes().SelectMany(t => t.GetProperties()))
        {
            if (property.ClrType == typeof(DateTime))
            {
                property.SetValueConverter(UtcConverter);
            }
            else if (property.ClrType == typeof(DateTime?))
            {
                property.SetValueConverter(NullableUtcConverter);
            }
        }
    }
}
