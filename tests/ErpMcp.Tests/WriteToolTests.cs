using ErpMcp.Data;
using ErpMcp.Domain;
using ErpMcp.Server.Tools;
using ErpMcp.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ErpMcp.Tests;

/// <summary>
/// The write tools, and above all the promise that nothing changes without <c>confirm=true</c>.
/// Every assertion about "nothing changed" is made against the database itself, not against what
/// the tool said it did.
/// </summary>
public sealed class WriteToolTests : IAsyncLifetime
{
    private ErpServerFixture _server = null!;

    public async ValueTask InitializeAsync()
    {
        _server = new ErpServerFixture();
        await _server.InitializeAsync();
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    /// <summary>Reads straight from the database, bypassing the tools entirely.</summary>
    private async Task<T> QueryAsync<T>(Func<ErpDbContext, Task<T>> query)
    {
        using var scope = _server.Factory.Services.CreateScope();
        return await query(scope.ServiceProvider.GetRequiredService<ErpDbContext>());
    }

    private Task<int> StockOnHandAsync(int productId, string warehouseCode) =>
        QueryAsync(db => db.StockLevels
            .Where(s => s.ProductId == productId && s.Warehouse!.Code == warehouseCode)
            .Select(s => s.QuantityOnHand)
            .FirstAsync());

    // ---------- adjust_stock ----------

    [Fact]
    public async Task A_stock_adjustment_without_confirm_previews_the_result_and_changes_nothing()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        var before = await StockOnHandAsync(1, "WH1");

        var preview = await warehouse.CallAsync<StockAdjustmentResult>("adjust_stock", new
        {
            productId = 1,
            warehouseCode = "WH1",
            quantityDelta = 25,
            reason = "Stock count correction",
        });

        preview.Applied.Should().BeFalse();
        preview.Summary.Should().StartWith("Would adjust");
        preview.QuantityBefore.Should().Be(before);
        preview.QuantityAfter.Should().Be(before + 25, "a preview states the real resulting quantity");

        (await StockOnHandAsync(1, "WH1")).Should().Be(before, "a preview must not change the database");

        var adjustments = await QueryAsync(db => db.StockAdjustments.CountAsync());
        adjustments.Should().Be(0, "nor may it leave an adjustment record behind");
    }

    [Fact]
    public async Task A_confirmed_stock_adjustment_is_applied_and_recorded()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        var before = await StockOnHandAsync(1, "WH1");

        var result = await warehouse.CallAsync<StockAdjustmentResult>("adjust_stock", new
        {
            productId = 1,
            warehouseCode = "WH1",
            quantityDelta = -5,
            reason = "Breakage during handling",
            confirm = true,
        });

        result.Applied.Should().BeTrue();
        result.Summary.Should().StartWith("Adjusted");
        result.QuantityAfter.Should().Be(before - 5);

        (await StockOnHandAsync(1, "WH1")).Should().Be(before - 5);

        var adjustment = await QueryAsync(db => db.StockAdjustments.SingleAsync());
        adjustment.QuantityDelta.Should().Be(-5);
        adjustment.Reason.Should().Be("Breakage during handling");
        adjustment.CreatedByUserId.Should().NotBe(0, "an adjustment records who made it");
    }

    [Fact]
    public async Task Stock_cannot_be_driven_below_zero()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        var before = await StockOnHandAsync(1, "WH1");

        var message = await warehouse.CallExpectingErrorAsync("adjust_stock", new
        {
            productId = 1,
            warehouseCode = "WH1",
            quantityDelta = -(before + 1),
            reason = "Trying to go negative",
            confirm = true,
        });

        message.Should().Contain("below zero").And.Contain(before.ToString());
        (await StockOnHandAsync(1, "WH1")).Should().Be(before);
    }

    [Theory]
    [InlineData(0, "cannot be zero")]
    public async Task A_pointless_adjustment_is_refused(int delta, string expected)
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        var message = await warehouse.CallExpectingErrorAsync("adjust_stock", new
        {
            productId = 1,
            warehouseCode = "WH1",
            quantityDelta = delta,
            reason = "Nothing",
            confirm = true,
        });

        message.Should().Contain(expected);
    }

    [Fact]
    public async Task An_adjustment_needs_a_reason()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        var message = await warehouse.CallExpectingErrorAsync("adjust_stock", new
        {
            productId = 1,
            warehouseCode = "WH1",
            quantityDelta = 5,
            reason = "   ",
            confirm = true,
        });

        message.Should().Contain("reason is required");
    }

    [Fact]
    public async Task A_warehouse_manager_cannot_adjust_stock_outside_their_scope()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        var before = await StockOnHandAsync(1, "WH3");

        var message = await warehouse.CallExpectingErrorAsync("adjust_stock", new
        {
            productId = 1,
            warehouseCode = "WH3",
            quantityDelta = 10,
            reason = "Out of scope",
            confirm = true,
        });

        // Deliberately the same message an unknown code gives, so the warehouses that exist
        // cannot be mapped by watching which codes answer differently.
        message.Should().Contain("No warehouse has the code 'WH3'");
        (await StockOnHandAsync(1, "WH3")).Should().Be(before);
    }

    // ---------- create_purchase_order ----------

    [Fact]
    public async Task A_purchase_order_preview_prices_the_lines_but_creates_nothing()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        var before = await QueryAsync(db => db.PurchaseOrders.CountAsync());

        var preview = await warehouse.CallAsync<PurchaseOrderDraftResult>("create_purchase_order", new
        {
            supplierName = "Northwind Fasteners",
            warehouseCode = "WH1",
            lines = new[] { new { productId = 1, quantity = 10 }, new { productId = 2, quantity = 4 } },
        });

        preview.Applied.Should().BeFalse();
        preview.Summary.Should().StartWith("Would create");
        preview.Number.Should().BeNull("a preview is rolled back, so the number it saw is not reserved");
        preview.Lines.Should().HaveCount(2);
        preview.TotalCost.Should().NotBeNull().And.BeGreaterThan(0);
        preview.Status.Should().Be("Draft");

        (await QueryAsync(db => db.PurchaseOrders.CountAsync())).Should().Be(before);
    }

    [Fact]
    public async Task A_confirmed_purchase_order_is_created_as_a_draft_with_its_lines()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");
        var before = await QueryAsync(db => db.PurchaseOrders.CountAsync());

        var result = await warehouse.CallAsync<PurchaseOrderDraftResult>("create_purchase_order", new
        {
            supplierName = "Northwind Fasteners",
            warehouseCode = "WH1",
            lines = new[] { new { productId = 1, quantity = 10 } },
            confirm = true,
        });

        result.Applied.Should().BeTrue();
        result.Number.Should().NotBeNullOrWhiteSpace();

        (await QueryAsync(db => db.PurchaseOrders.CountAsync())).Should().Be(before + 1);

        var created = await QueryAsync(db => db.PurchaseOrders
            .Include(o => o.Lines)
            .SingleAsync(o => o.Number == result.Number));

        created.Status.Should().Be(PurchaseOrderStatus.Draft, "this tool never places a real order");
        created.SupplierName.Should().Be("Northwind Fasteners");
        created.Lines.Should().ContainSingle().Which.Quantity.Should().Be(10);
    }

    [Fact]
    public async Task A_rolled_back_preview_does_not_consume_an_order_number()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        object order(string supplier, bool confirm) => new
        {
            supplierName = supplier,
            warehouseCode = "WH1",
            lines = new[] { new { productId = 1, quantity = 1 } },
            confirm,
        };

        var preview = await warehouse.CallAsync<PurchaseOrderDraftResult>("create_purchase_order", order("Previewed", false));
        var created = await warehouse.CallAsync<PurchaseOrderDraftResult>("create_purchase_order", order("Real", true));

        preview.Applied.Should().BeFalse();
        created.Number.Should().NotBeNull();

        var numbers = await QueryAsync(db => db.PurchaseOrders
            .Where(o => o.SupplierName == "Previewed" || o.SupplierName == "Real")
            .Select(o => o.SupplierName)
            .ToListAsync());

        numbers.Should().ContainSingle().Which.Should().Be("Real");
    }

    [Fact]
    public async Task A_purchase_order_needs_at_least_one_line()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        var message = await warehouse.CallExpectingErrorAsync("create_purchase_order", new
        {
            supplierName = "Nobody",
            warehouseCode = "WH1",
            lines = Array.Empty<object>(),
            confirm = true,
        });

        message.Should().Contain("At least one line is required");
    }

    [Fact]
    public async Task The_same_product_twice_is_refused_with_advice()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        var message = await warehouse.CallExpectingErrorAsync("create_purchase_order", new
        {
            supplierName = "Northwind Fasteners",
            warehouseCode = "WH1",
            lines = new[] { new { productId = 1, quantity = 2 }, new { productId = 1, quantity = 3 } },
            confirm = true,
        });

        message.Should().Contain("more than one line").And.Contain("Combine");
    }

    [Fact]
    public async Task An_unknown_product_is_named_rather_than_silently_dropped()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        var message = await warehouse.CallExpectingErrorAsync("create_purchase_order", new
        {
            supplierName = "Northwind Fasteners",
            warehouseCode = "WH1",
            lines = new[] { new { productId = 999_999, quantity = 1 } },
            confirm = true,
        });

        message.Should().Contain("999999");
    }

    [Fact]
    public async Task A_quantity_below_one_is_refused()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        var message = await warehouse.CallExpectingErrorAsync("create_purchase_order", new
        {
            supplierName = "Northwind Fasteners",
            warehouseCode = "WH1",
            lines = new[] { new { productId = 1, quantity = 0 } },
            confirm = true,
        });

        message.Should().Contain("at least 1");
    }

    // ---------- approve_leave_request ----------

    private Task<int> FirstPendingLeaveIdAsync() =>
        QueryAsync(db => db.LeaveRequests
            .Where(l => l.Status == LeaveStatus.Pending)
            .OrderBy(l => l.Id)
            .Select(l => l.Id)
            .FirstAsync());

    [Fact]
    public async Task A_leave_decision_without_confirm_leaves_the_request_pending()
    {
        await using var hr = await _server.ConnectAsync("hr.manager");
        var id = await FirstPendingLeaveIdAsync();

        var preview = await hr.CallAsync<LeaveDecisionResult>("approve_leave_request", new { leaveRequestId = id });

        preview.Applied.Should().BeFalse();
        preview.Summary.Should().StartWith("Would approve");
        preview.StatusBefore.Should().Be("Pending");
        preview.StatusAfter.Should().Be("Approved", "a preview says what it would become");
        preview.DayCount.Should().BeGreaterThan(0);

        var stored = await QueryAsync(db => db.LeaveRequests.SingleAsync(l => l.Id == id));
        stored.Status.Should().Be(LeaveStatus.Pending);
        stored.DecidedAt.Should().BeNull();
        stored.DecidedByUserId.Should().BeNull();
    }

    [Fact]
    public async Task A_confirmed_approval_records_who_decided_and_when()
    {
        await using var hr = await _server.ConnectAsync("hr.manager");
        var id = await FirstPendingLeaveIdAsync();

        var result = await hr.CallAsync<LeaveDecisionResult>("approve_leave_request", new
        {
            leaveRequestId = id,
            approve = true,
            note = "Cover arranged",
            confirm = true,
        });

        result.Applied.Should().BeTrue();
        result.StatusAfter.Should().Be("Approved");

        var stored = await QueryAsync(db => db.LeaveRequests.SingleAsync(l => l.Id == id));
        stored.Status.Should().Be(LeaveStatus.Approved);
        stored.DecidedAt.Should().NotBeNull();
        stored.DecidedByUserId.Should().NotBeNull();
        stored.DecisionNote.Should().Be("Cover arranged");
    }

    [Fact]
    public async Task Rejecting_without_a_note_is_refused()
    {
        await using var hr = await _server.ConnectAsync("hr.manager");
        var id = await FirstPendingLeaveIdAsync();

        var message = await hr.CallExpectingErrorAsync("approve_leave_request", new
        {
            leaveRequestId = id,
            approve = false,
            confirm = true,
        });

        message.Should().Contain("note is required");

        var stored = await QueryAsync(db => db.LeaveRequests.SingleAsync(l => l.Id == id));
        stored.Status.Should().Be(LeaveStatus.Pending);
    }

    [Fact]
    public async Task A_request_cannot_be_decided_twice()
    {
        await using var hr = await _server.ConnectAsync("hr.manager");
        var id = await FirstPendingLeaveIdAsync();

        await hr.CallAsync<LeaveDecisionResult>("approve_leave_request", new { leaveRequestId = id, confirm = true });

        var message = await hr.CallExpectingErrorAsync("approve_leave_request", new
        {
            leaveRequestId = id,
            confirm = true,
        });

        message.Should().Contain("already Approved");
    }

    [Fact]
    public async Task An_unknown_leave_request_is_reported_plainly()
    {
        await using var hr = await _server.ConnectAsync("hr.manager");

        var message = await hr.CallExpectingErrorAsync("approve_leave_request", new { leaveRequestId = 999_999 });

        message.Should().Contain("No leave request found");
        message.Should().NotContainAny("at ErpMcp.", ".cs:line");
    }

    // ---------- the guarantee itself ----------

    [Fact]
    public async Task A_preview_is_audited_as_PreviewOnly_and_a_confirmed_call_as_Success()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        await warehouse.CallAsync<StockAdjustmentResult>("adjust_stock", new
        {
            productId = 1, warehouseCode = "WH1", quantityDelta = 3, reason = "Preview",
        });
        await warehouse.CallAsync<StockAdjustmentResult>("adjust_stock", new
        {
            productId = 1, warehouseCode = "WH1", quantityDelta = 3, reason = "For real", confirm = true,
        });

        await using var admin = await _server.ConnectAsync("admin");
        var log = await admin.CallAsync<AuditLogResult>("get_audit_log", new { toolName = "adjust_stock", limit = 50 });

        log.Entries.Select(e => e.Status).Should().BeEquivalentTo(["Success", "PreviewOnly"]);
    }

    [Fact]
    public async Task A_read_tool_is_never_treated_as_a_write()
    {
        await using var admin = await _server.ConnectAsync("admin");

        await admin.CallAsync<ProductSearchResult>("search_products", new { limit = 1 });

        var log = await admin.CallAsync<AuditLogResult>("get_audit_log", new { toolName = "search_products", limit = 5 });

        log.Entries.Should().ContainSingle().Which.Status.Should().Be("Success",
            "only a tool marked [WriteTool] has a confirm step");
    }
}
