using Bogus;
using ErpMcp.Domain;
using Microsoft.EntityFrameworkCore;

namespace ErpMcp.Data;

/// <summary>
/// The demo users created by the seeder, together with the API keys generated for them. The keys
/// exist only in memory here; the database holds nothing but their hashes.
/// </summary>
/// <param name="Username">Login name.</param>
/// <param name="DisplayName">Human-readable name.</param>
/// <param name="Roles">Roles granted to the user.</param>
/// <param name="ApiKey">The generated key, printed once on first run.</param>
public sealed record SeededUser(string Username, string DisplayName, IReadOnlyList<ErpRole> Roles, string ApiKey);

/// <summary>Everything the seeder produced that the caller needs to show on first run.</summary>
/// <param name="Users">The seeded demo users and their one-time API keys.</param>
public sealed record SeedResult(IReadOnlyList<SeededUser> Users)
{
    public static SeedResult Empty { get; } = new([]);
}

/// <summary>
/// Fills an empty database with realistic fake data. Deterministic: the same
/// <see cref="Seed"/> always produces the same products, orders and employees, so the demo script
/// and the tests can rely on the numbers. API keys are the one exception — they are always random.
/// </summary>
public static class SeedData
{
    /// <summary>Fixed Bogus seed, so every clone of this repo gets the same demo database.</summary>
    public const int Seed = 20_260_101;

    public const int WarehouseCount = 3;
    public const int ProductCount = 200;
    public const int PurchaseOrderCount = 50;
    public const int SalesOrderCount = 300;
    public const int EmployeeCount = 40;

    public static readonly string[] DepartmentNames = ["Operations", "Sales", "Finance", "Engineering"];

    private static readonly string[] Categories =
        ["Fasteners", "Power Tools", "Hand Tools", "Safety Gear", "Electrical", "Plumbing", "Adhesives", "Measuring"];

    private static readonly string[] Regions = ["North", "South", "East", "West", "Central"];

    /// <summary>
    /// Applies migrations (or creates the schema) and seeds the database when it holds no users.
    /// Returns the generated demo API keys on a fresh database, or <see cref="SeedResult.Empty"/>
    /// when the database was already seeded.
    /// </summary>
    public static async Task<SeedResult> EnsureSeededAsync(
        ErpDbContext db,
        bool applyMigrations = true,
        CancellationToken cancellationToken = default)
    {
        if (applyMigrations && db.Database.IsRelational())
        {
            await db.Database.MigrateAsync(cancellationToken);
        }

        if (await db.Users.AnyAsync(cancellationToken))
        {
            return SeedResult.Empty;
        }

        return await SeedAsync(db, cancellationToken);
    }

    /// <summary>Seeds an empty database unconditionally. Used by tests against a fresh SQLite file.</summary>
    public static async Task<SeedResult> SeedAsync(ErpDbContext db, CancellationToken cancellationToken = default)
    {
        var faker = CreateSeededFaker();

        var warehouses = BuildWarehouses();
        db.Warehouses.AddRange(warehouses);
        await db.SaveChangesAsync(cancellationToken);

        var (users, seededUsers) = BuildUsers(warehouses);
        db.Users.AddRange(users);
        await db.SaveChangesAsync(cancellationToken);

        var departments = DepartmentNames.Select(n => new Department { Name = n }).ToList();
        db.Departments.AddRange(departments);

        var products = BuildProducts(faker);
        db.Products.AddRange(products);
        await db.SaveChangesAsync(cancellationToken);

        db.StockLevels.AddRange(BuildStockLevels(faker, products, warehouses));
        db.Employees.AddRange(BuildEmployees(faker, departments));
        await db.SaveChangesAsync(cancellationToken);

        var employees = await db.Employees.OrderBy(e => e.Id).ToListAsync(cancellationToken);
        db.LeaveRequests.AddRange(BuildLeaveRequests(faker, employees, users));

        var admin = users.Single(u => u.Username == "admin");
        var warehouseManager = users.Single(u => u.Username == "wh.manager");
        var salesRep = users.Single(u => u.Username == "sales.rep");

        db.PurchaseOrders.AddRange(BuildPurchaseOrders(faker, products, warehouses, warehouseManager, admin));
        db.SalesOrders.AddRange(BuildSalesOrders(faker, products, salesRep, admin));
        await db.SaveChangesAsync(cancellationToken);

        return new SeedResult(seededUsers);
    }

    /// <summary>
    /// Builds a <see cref="Faker"/> whose randomness is private to it.
    /// <para>
    /// Bogus's <c>Randomizer.Seed</c> is global static state: setting it makes two seeders running
    /// at once share and advance one generator, so neither produces its documented output. Giving
    /// every dataset the same local <see cref="Randomizer"/> keeps the seed deterministic however
    /// many databases are being seeded in parallel, which is exactly what the test suite does.
    /// </para>
    /// </summary>
    private static Faker CreateSeededFaker()
    {
        var randomizer = new Randomizer(Seed);

        var faker = new Faker("en") { Random = randomizer };
        faker.Date.Random = randomizer;
        faker.Name.Random = randomizer;
        faker.Company.Random = randomizer;
        faker.Commerce.Random = randomizer;

        return faker;
    }

    /// <summary>Midnight UTC on the given date. Every timestamp in this database is UTC.</summary>
    private static DateTime Utc(DateOnly date) =>
        DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

    private static List<Warehouse> BuildWarehouses() =>
    [
        new() { Code = "WH1", Name = "Karachi Central Warehouse", City = "Karachi" },
        new() { Code = "WH2", Name = "Lahore Distribution Centre", City = "Lahore" },
        new() { Code = "WH3", Name = "Dubai Export Hub", City = "Dubai" },
    ];

    private static (List<AppUser> Users, List<SeededUser> Seeded) BuildUsers(List<Warehouse> warehouses)
    {
        var definitions = new (string Username, string DisplayName, ErpRole[] Roles, int[] Warehouses)[]
        {
            ("admin", "Ayesha Admin", [ErpRole.Admin], []),
            ("wh.manager", "Waleed Warehouse", [ErpRole.WarehouseManager], [1, 2]),
            ("hr.manager", "Hina HR", [ErpRole.HrManager], []),
            ("sales.rep", "Samir Sales", [ErpRole.SalesRep], []),
        };

        var users = new List<AppUser>();
        var seeded = new List<SeededUser>();
        var now = DateTime.UtcNow;

        foreach (var (username, displayName, roles, warehouseOrdinals) in definitions)
        {
            var key = Domain.ApiKey.Generate();
            var (hash, salt, prefix) = Domain.ApiKey.Hash(key);

            var user = new AppUser
            {
                Username = username,
                DisplayName = displayName,
                ApiKeyHash = hash,
                ApiKeySalt = salt,
                ApiKeyPrefix = prefix,
                IsActive = true,
                CreatedAt = now,
                Roles = [.. roles.Select(r => new UserRoleAssignment { Role = r })],
                WarehouseScopes = [.. warehouseOrdinals.Select(o => new UserWarehouseScope { WarehouseId = warehouses[o - 1].Id })],
            };

            users.Add(user);
            seeded.Add(new SeededUser(username, displayName, roles, key));
        }

        return (users, seeded);
    }

    private static List<Product> BuildProducts(Faker faker)
    {
        var products = new List<Product>(ProductCount);
        var usedSkus = new HashSet<string>();

        for (var i = 1; i <= ProductCount; i++)
        {
            var category = faker.PickRandom(Categories);
            var cost = Math.Round(faker.Random.Decimal(1.5m, 900m), 2);

            string sku;
            do
            {
                sku = $"{category[..3].ToUpperInvariant()}-{faker.Random.Int(1000, 9999)}";
            }
            while (!usedSkus.Add(sku));

            products.Add(new Product
            {
                Sku = sku,
                Name = $"{faker.Commerce.ProductAdjective()} {faker.Commerce.ProductMaterial()} {faker.Commerce.ProductName()}",
                Category = category,
                Unit = faker.PickRandom("each", "box", "pack", "metre"),
                CostPrice = cost,
                ListPrice = Math.Round(cost * faker.Random.Decimal(1.25m, 2.4m), 2),
                IsDiscontinued = faker.Random.Bool(0.06f),
            });
        }

        return products;
    }

    private static List<StockLevel> BuildStockLevels(Faker faker, List<Product> products, List<Warehouse> warehouses)
    {
        var levels = new List<StockLevel>(products.Count * warehouses.Count);

        foreach (var product in products)
        {
            foreach (var warehouse in warehouses)
            {
                var reorder = faker.Random.Int(10, 60);
                levels.Add(new StockLevel
                {
                    ProductId = product.Id,
                    WarehouseId = warehouse.Id,
                    ReorderLevel = reorder,
                    // Roughly a fifth of rows land under the reorder level, so "what is low in
                    // stock?" has something to find in every warehouse.
                    QuantityOnHand = faker.Random.Bool(0.2f)
                        ? faker.Random.Int(0, reorder - 1)
                        : faker.Random.Int(reorder, reorder + 400),
                });
            }
        }

        return levels;
    }

    private static List<Employee> BuildEmployees(Faker faker, List<Department> departments)
    {
        var employees = new List<Employee>(EmployeeCount);

        for (var i = 1; i <= EmployeeCount; i++)
        {
            var first = faker.Name.FirstName();
            var last = faker.Name.LastName();
            var department = faker.PickRandom(departments);

            employees.Add(new Employee
            {
                EmployeeNumber = $"EMP-{i:D4}",
                FirstName = first,
                LastName = last,
                JobTitle = faker.Name.JobTitle(),
                Email = $"{first.ToLowerInvariant()}.{last.ToLowerInvariant()}@example.test",
                Department = department,
                HireDate = DateOnly.FromDateTime(faker.Date.Past(8, DateTime.UtcNow.AddYears(-1))),
                AnnualSalary = Math.Round(faker.Random.Decimal(900_000m, 7_200_000m), 2),
                IsActive = faker.Random.Bool(0.93f),
            });
        }

        return employees;
    }

    private static List<LeaveRequest> BuildLeaveRequests(Faker faker, List<Employee> employees, List<AppUser> users)
    {
        var hrManager = users.Single(u => u.Username == "hr.manager");
        var requests = new List<LeaveRequest>();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);

        foreach (var employee in employees)
        {
            var count = faker.Random.Int(1, 3);
            for (var i = 0; i < count; i++)
            {
                // Spread requests from three months back to three weeks ahead, so "pending leave
                // next week" always has candidates.
                var start = today.AddDays(faker.Random.Int(-90, 21));
                var status = start >= today
                    ? faker.PickRandom(LeaveStatus.Pending, LeaveStatus.Pending, LeaveStatus.Approved)
                    : faker.PickRandom(LeaveStatus.Approved, LeaveStatus.Rejected, LeaveStatus.Approved);

                requests.Add(new LeaveRequest
                {
                    EmployeeId = employee.Id,
                    Type = faker.PickRandom<LeaveType>(),
                    Status = status,
                    StartDate = start,
                    EndDate = start.AddDays(faker.Random.Int(0, 6)),
                    Reason = faker.PickRandom(
                        "Family event", "Medical appointment", "Annual holiday",
                        "Personal matter", "Travel", "Exam leave"),
                    RequestedAt = Utc(start.AddDays(-faker.Random.Int(3, 30))),
                    DecidedAt = status == LeaveStatus.Pending
                        ? null
                        : Utc(start.AddDays(-faker.Random.Int(0, 3))),
                    DecidedByUserId = status == LeaveStatus.Pending ? null : hrManager.Id,
                    DecisionNote = status == LeaveStatus.Pending ? null : "Processed by HR",
                });
            }
        }

        return requests;
    }

    private static List<PurchaseOrder> BuildPurchaseOrders(
        Faker faker,
        List<Product> products,
        List<Warehouse> warehouses,
        AppUser warehouseManager,
        AppUser admin)
    {
        var orders = new List<PurchaseOrder>(PurchaseOrderCount);

        for (var i = 1; i <= PurchaseOrderCount; i++)
        {
            var warehouse = faker.PickRandom(warehouses);
            var orderedAt = faker.Date.Past(1, DateTime.UtcNow.AddDays(-1));
            var creator = warehouse.Code == "WH3" ? admin : warehouseManager;

            var order = new PurchaseOrder
            {
                Number = $"PO-{2026}-{i:D4}",
                SupplierName = faker.Company.CompanyName(),
                WarehouseId = warehouse.Id,
                Status = faker.PickRandom<PurchaseOrderStatus>(),
                OrderedAt = orderedAt,
                ExpectedAt = orderedAt.AddDays(faker.Random.Int(5, 45)),
                CreatedByUserId = creator.Id,
            };

            foreach (var product in faker.PickRandom(products, faker.Random.Int(1, 5)))
            {
                order.Lines.Add(new PurchaseOrderLine
                {
                    ProductId = product.Id,
                    Quantity = faker.Random.Int(5, 250),
                    UnitCost = product.CostPrice,
                });
            }

            orders.Add(order);
        }

        return orders;
    }

    private static List<SalesOrder> BuildSalesOrders(Faker faker, List<Product> products, AppUser salesRep, AppUser admin)
    {
        var orders = new List<SalesOrder>(SalesOrderCount);

        for (var i = 1; i <= SalesOrderCount; i++)
        {
            // Two thirds belong to sales.rep so the row-level demo has plenty to show, and a third
            // belong to someone else so the restriction is visible.
            var owner = faker.Random.Bool(0.66f) ? salesRep : admin;

            var order = new SalesOrder
            {
                Number = $"SO-{2026}-{i:D4}",
                CustomerName = faker.Company.CompanyName(),
                Region = faker.PickRandom(Regions),
                Status = faker.PickRandom<SalesOrderStatus>(),
                OrderedAt = faker.Date.Past(1, DateTime.UtcNow.AddDays(-1)),
                SalesRepUserId = owner.Id,
            };

            foreach (var product in faker.PickRandom(products, faker.Random.Int(1, 6)))
            {
                order.Lines.Add(new SalesOrderLine
                {
                    ProductId = product.Id,
                    Quantity = faker.Random.Int(1, 40),
                    UnitPrice = product.ListPrice,
                });
            }

            orders.Add(order);
        }

        return orders;
    }
}
