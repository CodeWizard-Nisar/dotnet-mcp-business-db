using ErpMcp.Domain;
using ErpMcp.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ErpMcp.Tests;

public sealed class SeedDataTests : IAsyncLifetime
{
    private SeededDatabase _fixture = null!;

    public async ValueTask InitializeAsync() => _fixture = await SeededDatabase.CreateAsync();

    public async ValueTask DisposeAsync() => await _fixture.DisposeAsync();

    [Fact]
    public async Task Seeds_the_domain_volumes_the_demo_script_expects()
    {
        await using var db = _fixture.NewContext();

        (await db.Warehouses.CountAsync()).Should().Be(3);
        (await db.Products.CountAsync()).Should().Be(200);
        (await db.PurchaseOrders.CountAsync()).Should().Be(50);
        (await db.SalesOrders.CountAsync()).Should().Be(300);
        (await db.Employees.CountAsync()).Should().Be(40);
        (await db.Departments.CountAsync()).Should().Be(4);
    }

    [Fact]
    public async Task Gives_every_product_a_stock_row_in_every_warehouse()
    {
        await using var db = _fixture.NewContext();

        (await db.StockLevels.CountAsync()).Should().Be(600);

        var perWarehouse = await db.StockLevels
            .GroupBy(s => s.WarehouseId)
            .Select(g => g.Count())
            .ToListAsync();

        perWarehouse.Should().AllSatisfy(count => count.Should().Be(200));
    }

    [Fact]
    public async Task Leaves_some_stock_below_the_reorder_level_in_each_warehouse()
    {
        await using var db = _fixture.NewContext();

        var lowByWarehouse = await db.StockLevels
            .Where(s => s.QuantityOnHand < s.ReorderLevel)
            .GroupBy(s => s.WarehouseId)
            .Select(g => new { WarehouseId = g.Key, Count = g.Count() })
            .ToListAsync();

        lowByWarehouse.Should().HaveCount(3);
        lowByWarehouse.Should().AllSatisfy(x => x.Count.Should().BeGreaterThan(0));
    }

    [Fact]
    public async Task Creates_the_four_demo_users_with_their_roles()
    {
        await using var db = _fixture.NewContext();

        var users = await db.Users.Include(u => u.Roles).ToDictionaryAsync(u => u.Username);

        users.Keys.Should().BeEquivalentTo("admin", "wh.manager", "hr.manager", "sales.rep");
        users["admin"].Roles.Select(r => r.Role).Should().BeEquivalentTo([ErpRole.Admin]);
        users["wh.manager"].Roles.Select(r => r.Role).Should().BeEquivalentTo([ErpRole.WarehouseManager]);
        users["hr.manager"].Roles.Select(r => r.Role).Should().BeEquivalentTo([ErpRole.HrManager]);
        users["sales.rep"].Roles.Select(r => r.Role).Should().BeEquivalentTo([ErpRole.SalesRep]);
    }

    [Fact]
    public async Task Stores_api_keys_only_as_salted_hashes()
    {
        await using var db = _fixture.NewContext();

        var users = await db.Users.ToListAsync();
        var keys = _fixture.Seed.Users.ToDictionary(u => u.Username, u => u.ApiKey);

        keys.Should().HaveCount(4);

        foreach (var user in users)
        {
            var key = keys[user.Username];

            key.Should().StartWith(ApiKey.Prefix);
            user.ApiKeyHash.Should().NotContain(key);
            user.ApiKeyPrefix.Should().Be(ApiKey.LookupPrefixOf(key));
            ApiKey.Verify(key, user.ApiKeyHash, user.ApiKeySalt).Should().BeTrue();
        }

        // A key belonging to one user must not validate against another user's hash.
        var admin = users.Single(u => u.Username == "admin");
        ApiKey.Verify(keys["sales.rep"], admin.ApiKeyHash, admin.ApiKeySalt).Should().BeFalse();
    }

    [Fact]
    public async Task Scopes_the_warehouse_manager_to_warehouses_one_and_two()
    {
        await using var db = _fixture.NewContext();

        var manager = await db.Users
            .Include(u => u.WarehouseScopes).ThenInclude(s => s.Warehouse)
            .SingleAsync(u => u.Username == "wh.manager");

        manager.WarehouseScopes.Select(s => s.Warehouse!.Code).Should().BeEquivalentTo("WH1", "WH2");

        var admin = await db.Users.Include(u => u.WarehouseScopes).SingleAsync(u => u.Username == "admin");
        admin.WarehouseScopes.Should().BeEmpty("an empty scope means every warehouse");
    }

    [Fact]
    public async Task Gives_the_sales_rep_most_but_not_all_sales_orders()
    {
        await using var db = _fixture.NewContext();

        var rep = await db.Users.SingleAsync(u => u.Username == "sales.rep");
        var own = await db.SalesOrders.CountAsync(o => o.SalesRepUserId == rep.Id);
        var others = await db.SalesOrders.CountAsync(o => o.SalesRepUserId != rep.Id);

        own.Should().BeGreaterThan(0);
        others.Should().BeGreaterThan(0, "the row-level demo needs orders the rep may not see");
        (own + others).Should().Be(300);
    }

    [Fact]
    public async Task Leaves_pending_leave_requests_in_the_coming_weeks()
    {
        await using var db = _fixture.NewContext();

        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var pendingSoon = await db.LeaveRequests
            .CountAsync(l => l.Status == LeaveStatus.Pending && l.StartDate >= today && l.StartDate <= today.AddDays(21));

        pendingSoon.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Decided_leave_requests_record_who_decided_them()
    {
        await using var db = _fixture.NewContext();

        var hr = await db.Users.SingleAsync(u => u.Username == "hr.manager");

        var decided = await db.LeaveRequests.Where(l => l.Status != LeaveStatus.Pending).ToListAsync();
        decided.Should().NotBeEmpty();
        decided.Should().AllSatisfy(l =>
        {
            l.DecidedByUserId.Should().Be(hr.Id);
            l.DecidedAt.Should().NotBeNull();
        });

        var pending = await db.LeaveRequests.Where(l => l.Status == LeaveStatus.Pending).ToListAsync();
        pending.Should().AllSatisfy(l =>
        {
            l.DecidedByUserId.Should().BeNull();
            l.DecidedAt.Should().BeNull();
        });
    }

    [Fact]
    public async Task Every_order_has_at_least_one_line_priced_from_its_product()
    {
        await using var db = _fixture.NewContext();

        var salesOrders = await db.SalesOrders.Include(o => o.Lines).ThenInclude(l => l.Product).Take(25).ToListAsync();
        salesOrders.Should().AllSatisfy(o =>
        {
            o.Lines.Should().NotBeEmpty();
            o.Lines.Should().AllSatisfy(l => l.UnitPrice.Should().Be(l.Product!.ListPrice));
        });

        var purchaseOrders = await db.PurchaseOrders.Include(o => o.Lines).ThenInclude(l => l.Product).Take(25).ToListAsync();
        purchaseOrders.Should().AllSatisfy(o =>
        {
            o.Lines.Should().NotBeEmpty();
            o.Lines.Should().AllSatisfy(l => l.UnitCost.Should().Be(l.Product!.CostPrice));
        });
    }

    [Fact]
    public async Task Uses_no_real_company_names_for_people()
    {
        await using var db = _fixture.NewContext();

        var emails = await db.Employees.Select(e => e.Email).ToListAsync();
        emails.Should().AllSatisfy(e => e.Should().EndWith("@example.test"));
    }

    [Fact]
    public async Task Is_deterministic_apart_from_the_api_keys()
    {
        await using var other = await SeededDatabase.CreateAsync();

        await using var first = _fixture.NewContext();
        await using var second = other.NewContext();

        var firstSkus = await first.Products.OrderBy(p => p.Id).Select(p => p.Sku).ToListAsync();
        var secondSkus = await second.Products.OrderBy(p => p.Id).Select(p => p.Sku).ToListAsync();

        secondSkus.Should().Equal(firstSkus);

        var firstKeys = _fixture.Seed.Users.Select(u => u.ApiKey);
        var secondKeys = other.Seed.Users.Select(u => u.ApiKey);
        secondKeys.Should().NotIntersectWith(firstKeys, "keys must be random on every run");
    }

    [Fact]
    public async Task Does_not_reseed_a_database_that_already_holds_users()
    {
        await using var db = _fixture.NewContext();

        var again = await Data.SeedData.EnsureSeededAsync(db, applyMigrations: false);

        again.Users.Should().BeEmpty();
        (await db.Products.CountAsync()).Should().Be(200);
    }
}
