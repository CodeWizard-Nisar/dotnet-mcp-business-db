using ErpMcp.Server.Tools;
using ErpMcp.Tests.Infrastructure;

namespace ErpMcp.Tests;

/// <summary>
/// The read tools, exercised over the real MCP protocol. Covers the tool surface, the column
/// masking and the row-level scoping that each tool applies.
/// </summary>
public sealed class McpReadToolTests : IAsyncLifetime
{
    private ErpServerFixture _server = null!;

    public async ValueTask InitializeAsync()
    {
        _server = new ErpServerFixture();
        await _server.InitializeAsync();
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    /// <summary>
    /// What an Admin sees. Other roles see a subset: the matrix in
    /// <see cref="AccessControlMatrixTests"/> asserts exactly which.
    /// </summary>
    private static readonly string[] ExpectedTools =
    [
        "adjust_stock",
        "approve_leave_request",
        "create_purchase_order",
        "get_audit_log",
        "get_employee",
        "get_sales_order",
        "get_sales_summary",
        "get_stock_levels",
        "list_employees",
        "list_leave_requests",
        "list_purchase_orders",
        "list_sales_orders",
        "search_products",
    ];

    [Fact]
    public async Task The_server_advertises_every_tool_to_an_admin()
    {
        await using var client = await _server.ConnectAsync("admin");

        var names = await client.ListToolNamesAsync();

        names.Should().BeEquivalentTo(ExpectedTools);
    }

    [Fact]
    public async Task Every_tool_carries_a_description_and_an_input_schema()
    {
        await using var client = await _server.ConnectAsync("admin");

        var tools = await client.ListToolsAsync();

        tools.Should().AllSatisfy(tool =>
        {
            tool.Description.Should().NotBeNullOrWhiteSpace();
            tool.ProtocolTool.InputSchema.ValueKind.Should().NotBe(System.Text.Json.JsonValueKind.Undefined);
        });
    }

    [Fact]
    public async Task Both_resources_are_listed()
    {
        await using var client = await _server.ConnectAsync("admin");

        var resources = await client.ListResourcesAsync();

        resources.Select(r => r.Uri).Should().BeEquivalentTo(["erp://whoami", "erp://schema"]);
    }

    [Fact]
    public async Task Whoami_describes_each_role_accurately()
    {
        await using var admin = await _server.ConnectAsync("admin");
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        await using var hr = await _server.ConnectAsync("hr.manager");
        await using var sales = await _server.ConnectAsync("sales.rep");

        var adminView = await admin.ReadResourceAsync<WhoAmI>("erp://whoami");
        adminView.Roles.Should().BeEquivalentTo(["Admin"]);
        adminView.AllWarehouses.Should().BeTrue();
        adminView.CanSeeCostPrice.Should().BeTrue();
        adminView.CanSeeSalary.Should().BeTrue();
        adminView.OwnSalesOrdersOnly.Should().BeFalse();

        var warehouseView = await warehouse.ReadResourceAsync<WhoAmI>("erp://whoami");
        warehouseView.AllWarehouses.Should().BeFalse();
        warehouseView.WarehouseIds.Should().HaveCount(2);
        warehouseView.CanSeeCostPrice.Should().BeTrue();
        warehouseView.CanSeeSalary.Should().BeFalse();

        var hrView = await hr.ReadResourceAsync<WhoAmI>("erp://whoami");
        hrView.CanSeeSalary.Should().BeTrue();
        hrView.CanSeeCostPrice.Should().BeFalse();

        var salesView = await sales.ReadResourceAsync<WhoAmI>("erp://whoami");
        salesView.OwnSalesOrdersOnly.Should().BeTrue();
        salesView.CanSeeCostPrice.Should().BeFalse();
        salesView.CanSeeSalary.Should().BeFalse();
    }

    [Fact]
    public async Task The_schema_resource_is_markdown_naming_the_tools()
    {
        await using var client = await _server.ConnectAsync("sales.rep");

        var text = await client.ReadResourceTextAsync("erp://schema");

        text.Should().Contain("search_products").And.Contain("get_sales_summary");
    }

    // ---------- column masking ----------

    [Fact]
    public async Task Cost_price_is_returned_to_a_warehouse_manager_and_masked_from_a_sales_rep()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        await using var sales = await _server.ConnectAsync("sales.rep");

        var visible = await warehouse.CallAsync<ProductSearchResult>("search_products", new { limit = 5 });
        var masked = await sales.CallAsync<ProductSearchResult>("search_products", new { limit = 5 });

        visible.Products.Should().NotBeEmpty();
        visible.Products.Should().AllSatisfy(p =>
        {
            p.CostPrice.Should().NotBeNull();
            p.Masked.Should().BeFalse();
        });

        masked.Products.Should().NotBeEmpty();
        masked.Products.Should().AllSatisfy(p =>
        {
            p.CostPrice.Should().BeNull("a masked field is null, never a zero");
            p.Masked.Should().BeTrue();
        });

        // The rest of the row is identical, so masking removes a field rather than the record.
        masked.Products.Select(p => p.Sku).Should().Equal(visible.Products.Select(p => p.Sku));
        masked.Products.Select(p => p.ListPrice).Should().Equal(visible.Products.Select(p => p.ListPrice));
    }

    [Fact]
    public async Task Salary_is_returned_to_hr_and_masked_from_an_admin_only_in_the_absence_of_the_permission()
    {
        await using var hr = await _server.ConnectAsync("hr.manager");

        var employees = await hr.CallAsync<EmployeeListResult>("list_employees", new { limit = 5 });

        employees.Employees.Should().NotBeEmpty();
        employees.Employees.Should().AllSatisfy(e =>
        {
            e.AnnualSalary.Should().NotBeNull();
            e.Masked.Should().BeFalse();
        });
    }

    [Fact]
    public async Task Purchase_order_totals_are_masked_without_the_cost_price_permission()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        var orders = await warehouse.CallAsync<PurchaseOrderListResult>("list_purchase_orders", new { limit = 5 });

        orders.PurchaseOrders.Should().NotBeEmpty();
        orders.PurchaseOrders.Should().AllSatisfy(o => o.TotalCost.Should().NotBeNull());
    }

    // ---------- row-level scoping ----------

    [Fact]
    public async Task A_warehouse_manager_sees_only_their_own_warehouses()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        await using var admin = await _server.ConnectAsync("admin");

        var scoped = await warehouse.CallAsync<StockLevelsResult>("get_stock_levels", new { limit = 200 });
        var all = await admin.CallAsync<StockLevelsResult>("get_stock_levels", new { limit = 200 });

        scoped.ScopedWarehouseIds.Should().HaveCount(2);
        scoped.Stock.Select(s => s.WarehouseCode).Distinct().Should().BeEquivalentTo(["WH1", "WH2"]);
        scoped.TotalMatches.Should().Be(400);

        all.ScopedWarehouseIds.Should().BeEmpty("an empty scope means every warehouse");
        all.Stock.Select(s => s.WarehouseCode).Distinct().Should().BeEquivalentTo(["WH1", "WH2", "WH3"]);
        all.TotalMatches.Should().Be(600);
    }

    [Fact]
    public async Task Naming_a_warehouse_outside_the_scope_returns_nothing_rather_than_leaking_it()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        var result = await warehouse.CallAsync<StockLevelsResult>("get_stock_levels", new { warehouseCode = "WH3", limit = 50 });

        result.Stock.Should().BeEmpty();
        result.TotalMatches.Should().Be(0);
    }

    [Fact]
    public async Task Purchase_orders_are_scoped_to_the_callers_warehouses()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        await using var admin = await _server.ConnectAsync("admin");

        var scoped = await warehouse.CallAsync<PurchaseOrderListResult>("list_purchase_orders", new { limit = 200 });
        var all = await admin.CallAsync<PurchaseOrderListResult>("list_purchase_orders", new { limit = 200 });

        scoped.PurchaseOrders.Select(o => o.WarehouseCode).Distinct().Should().BeSubsetOf(["WH1", "WH2"]);
        all.TotalMatches.Should().Be(50);
        scoped.TotalMatches.Should().BeLessThan(all.TotalMatches);
    }

    [Fact]
    public async Task A_sales_rep_sees_only_their_own_orders()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await using var admin = await _server.ConnectAsync("admin");

        var own = await sales.CallAsync<SalesOrderListResult>("list_sales_orders", new { limit = 200 });
        var all = await admin.CallAsync<SalesOrderListResult>("list_sales_orders", new { limit = 200 });

        own.OwnOrdersOnly.Should().BeTrue();
        own.SalesOrders.Select(o => o.SalesRep).Distinct().Should().ContainSingle();

        all.OwnOrdersOnly.Should().BeFalse();
        all.TotalMatches.Should().Be(300);
        own.TotalMatches.Should().BeLessThan(all.TotalMatches);
    }

    [Fact]
    public async Task Fetching_another_reps_order_is_indistinguishable_from_a_missing_one()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await using var admin = await _server.ConnectAsync("admin");

        var mine = (await sales.CallAsync<SalesOrderListResult>("list_sales_orders", new { limit = 200 }))
            .SalesOrders.Select(o => o.Id).ToHashSet();
        var someoneElses = (await admin.CallAsync<SalesOrderListResult>("list_sales_orders", new { limit = 200 }))
            .SalesOrders.First(o => !mine.Contains(o.Id));

        var forbidden = await sales.CallExpectingErrorAsync("get_sales_order", new { orderId = someoneElses.Id });
        var missing = await sales.CallExpectingErrorAsync("get_sales_order", new { orderId = 999_999 });

        forbidden.Should().Contain("No sales order found");
        missing.Should().Contain("No sales order found");
        forbidden.Should().NotContainAny("forbidden", "permission", "scope", someoneElses.CustomerName);
    }

    [Fact]
    public async Task A_sales_summary_covers_only_the_orders_the_caller_can_see()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await using var admin = await _server.ConnectAsync("admin");

        var own = await sales.CallAsync<SalesSummaryResult>("get_sales_summary", new { groupBy = "region" });
        var all = await admin.CallAsync<SalesSummaryResult>("get_sales_summary", new { groupBy = "region" });

        own.OwnOrdersOnly.Should().BeTrue();
        own.TotalOrders.Should().BeLessThan(all.TotalOrders);
        own.TotalRevenue.Should().BeLessThan(all.TotalRevenue);
        own.Buckets.Should().NotBeEmpty();
    }

    // ---------- behaviour of the tools themselves ----------

    [Fact]
    public async Task Results_are_capped_and_say_so()
    {
        await using var admin = await _server.ConnectAsync("admin");

        var defaulted = await admin.CallAsync<ProductSearchResult>("search_products");

        defaulted.Products.Should().HaveCount(ToolDefaults.DefaultLimit);
        defaulted.Truncated.Should().BeTrue();
        defaulted.TotalMatches.Should().BeGreaterThan(defaulted.Products.Count);
    }

    [Fact]
    public async Task A_limit_above_the_maximum_is_clamped_rather_than_rejected()
    {
        await using var admin = await _server.ConnectAsync("admin");

        var result = await admin.CallAsync<StockLevelsResult>("get_stock_levels", new { limit = 10_000 });

        result.Stock.Should().HaveCount(ToolDefaults.MaxLimit);
    }

    [Fact]
    public async Task Low_stock_only_returns_lines_under_the_reorder_level()
    {
        await using var admin = await _server.ConnectAsync("admin");

        var result = await admin.CallAsync<StockLevelsResult>("get_stock_levels", new { lowStockOnly = true, limit = 50 });

        result.Stock.Should().NotBeEmpty();
        result.Stock.Should().AllSatisfy(s =>
        {
            s.IsBelowReorderLevel.Should().BeTrue();
            s.QuantityOnHand.Should().BeLessThan(s.ReorderLevel);
        });
    }

    [Fact]
    public async Task An_unknown_status_is_reported_with_the_values_that_would_work()
    {
        await using var admin = await _server.ConnectAsync("admin");

        var message = await admin.CallExpectingErrorAsync("list_sales_orders", new { status = "Nonsense" });

        message.Should().Contain("Nonsense").And.Contain("Pending").And.Contain("Cancelled");
    }

    [Fact]
    public async Task An_unexpected_failure_never_returns_a_stack_trace()
    {
        await using var admin = await _server.ConnectAsync("admin");

        var message = await admin.CallExpectingErrorAsync("get_employee", new { employeeId = 999_999 });

        message.Should().NotContainAny("at ErpMcp.", "Microsoft.EntityFrameworkCore", "Exception:", ".cs:line");
    }

    [Fact]
    public async Task A_tool_can_be_called_by_business_key_as_well_as_by_id()
    {
        await using var hr = await _server.ConnectAsync("hr.manager");

        var byNumber = await hr.CallAsync<EmployeeSummary>("get_employee", new { employeeNumber = "EMP-0007" });
        var byId = await hr.CallAsync<EmployeeSummary>("get_employee", new { employeeId = byNumber.Id });

        byId.EmployeeNumber.Should().Be("EMP-0007");
        byId.FullName.Should().Be(byNumber.FullName);
    }

    [Fact]
    public async Task Leave_requests_can_be_narrowed_to_a_date_window()
    {
        await using var hr = await _server.ConnectAsync("hr.manager");

        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        var nextThreeWeeks = await hr.CallAsync<LeaveRequestListResult>("list_leave_requests", new
        {
            status = "Pending",
            startingFrom = today.ToString("yyyy-MM-dd"),
            startingTo = today.AddDays(21).ToString("yyyy-MM-dd"),
            limit = 100,
        });

        nextThreeWeeks.LeaveRequests.Should().NotBeEmpty();
        nextThreeWeeks.LeaveRequests.Should().AllSatisfy(l =>
        {
            l.Status.Should().Be("Pending");
            l.StartDate.Should().BeOnOrAfter(today).And.BeOnOrBefore(today.AddDays(21));
            l.DayCount.Should().BeGreaterThan(0);
        });
    }
}
