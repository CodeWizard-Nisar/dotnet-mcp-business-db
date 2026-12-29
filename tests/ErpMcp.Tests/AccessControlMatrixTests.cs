using ErpMcp.Domain;
using ErpMcp.Security;
using ErpMcp.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace ErpMcp.Tests;

/// <summary>
/// What a role may do with a tool: see and call it, or not see it at all.
/// </summary>
public enum ToolAccess
{
    /// <summary>Listed in <c>tools/list</c> and callable.</summary>
    Allowed,

    /// <summary>Not listed, and refused if called anyway.</summary>
    Denied,
}

/// <summary>
/// The access-control matrix: every role against every tool, asserted twice over the real
/// protocol — once for what <c>tools/list</c> shows, and once for what <c>tools/call</c> does
/// when the caller ignores the list and calls the tool anyway.
/// <para>
/// This table is the specification. If a permission changes in <see cref="AccessPolicy"/> without
/// a deliberate change here, these tests fail, which is the point: the rules cannot drift quietly.
/// </para>
/// </summary>
public sealed class AccessControlMatrixTests : IAsyncLifetime
{
    private ErpServerFixture _server = null!;

    public async ValueTask InitializeAsync()
    {
        _server = new ErpServerFixture();
        await _server.InitializeAsync();
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    private const ToolAccess Yes = ToolAccess.Allowed;
    private const ToolAccess No = ToolAccess.Denied;

    /// <summary>Every (user, tool) pair this server supports, and the expected outcome.</summary>
    public static TheoryData<string, string, ToolAccess> Matrix()
    {
        var data = new TheoryData<string, string, ToolAccess>();

        // tool name, then the outcome for admin, wh.manager, hr.manager, sales.rep in that order.
        (string Tool, ToolAccess Admin, ToolAccess Warehouse, ToolAccess Hr, ToolAccess Sales)[] rows =
        [
            ("search_products",      Yes, Yes, No,  Yes),
            ("get_stock_levels",     Yes, Yes, No,  Yes),
            ("list_purchase_orders", Yes, Yes, No,  No),
            ("list_sales_orders",    Yes, No,  No,  Yes),
            ("get_sales_order",      Yes, No,  No,  Yes),
            ("get_sales_summary",    Yes, No,  No,  Yes),
            ("list_employees",       Yes, No,  Yes, No),
            ("get_employee",         Yes, No,  Yes, No),
            ("list_leave_requests",  Yes, No,  Yes, No),
            ("get_audit_log",        Yes, No,  No,  No),

            // Write tools.
            ("adjust_stock",          Yes, Yes, No,  No),
            ("create_purchase_order", Yes, Yes, No,  No),
            ("approve_leave_request", Yes, No,  Yes, No),
        ];

        foreach (var row in rows)
        {
            data.Add("admin", row.Tool, row.Admin);
            data.Add("wh.manager", row.Tool, row.Warehouse);
            data.Add("hr.manager", row.Tool, row.Hr);
            data.Add("sales.rep", row.Tool, row.Sales);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task Tools_list_shows_exactly_the_allowed_tools(string username, string tool, ToolAccess expected)
    {
        await using var client = await _server.ConnectAsync(username);

        var listed = await client.ListToolNamesAsync();

        if (expected is ToolAccess.Allowed)
        {
            listed.Should().Contain(tool);
        }
        else
        {
            listed.Should().NotContain(tool);
        }
    }

    [Theory]
    [MemberData(nameof(Matrix))]
    public async Task Calling_a_tool_directly_obeys_the_same_rule(string username, string tool, ToolAccess expected)
    {
        await using var client = await _server.ConnectAsync(username);

        var result = await client.CallRawAsync(tool, MinimalArgumentsFor(tool));

        var message = string.Join(
            " ",
            result.Content.OfType<ModelContextProtocol.Protocol.TextContentBlock>().Select(c => c.Text));

        if (expected is ToolAccess.Allowed)
        {
            // An allowed call may still fail on its own terms — a bad id, a missing argument.
            // What this matrix asserts is narrower and more precise: access control did not stand
            // in the way. That the tools themselves work is the job of the other test classes.
            message.Should().NotContain("Access denied", "{0} is allowed to call {1}", username, tool);
        }
        else
        {
            result.IsError.Should().BeTrue("{0} must not be able to call {1}", username, tool);

            message.Should().Contain("Access denied")
                .And.Contain("permission", "the caller should learn why, not just that it failed");
        }
    }

    /// <summary>
    /// Hiding a tool is not access control on its own: a client that remembers a tool from an
    /// earlier session, or simply guesses the name, must still be refused.
    /// </summary>
    private static object? MinimalArgumentsFor(string tool) => tool switch
    {
        "get_sales_order" => new { orderId = 1 },
        "get_employee" => new { employeeId = 1 },

        // Write tools get valid-looking arguments and no confirm, so an allowed caller produces a
        // preview and a denied one is refused before any of it is looked at.
        "adjust_stock" => new { productId = 1, warehouseCode = "WH1", quantityDelta = 1, reason = "Access matrix" },
        "create_purchase_order" => new
        {
            supplierName = "Matrix Supplies",
            warehouseCode = "WH1",
            lines = new[] { new { productId = 1, quantity = 1 } },
        },
        "approve_leave_request" => new { leaveRequestId = 1 },
        _ => null,
    };

    [Fact]
    public void Every_registered_tool_declares_the_permission_it_needs()
    {
        var permissions = _server.Factory.Services.GetRequiredService<Server.Startup.ToolPermissions>();

        permissions.UndeclaredTools.Should().BeEmpty(
            "a tool with no [RequiresPermission] is refused at runtime; it should never reach a build");
    }

    [Fact]
    public void The_matrix_covers_every_registered_tool()
    {
        var permissions = _server.Factory.Services.GetRequiredService<Server.Startup.ToolPermissions>();
        var covered = Matrix().Select(row => row.Data.Item2).Distinct();

        covered.Should().BeEquivalentTo(
            permissions.All.Keys,
            "a tool missing from the matrix would be shipped with its access rules untested");
    }

    [Fact]
    public async Task A_tool_that_does_not_exist_is_refused_rather_than_reported_as_unavailable()
    {
        await using var client = await _server.ConnectAsync("admin");

        var result = await client.CallRawAsync("drop_all_tables");

        result.IsError.Should().BeTrue();
    }

    [Theory]
    [InlineData(ErpRole.Admin, Permission.ReadAuditLog, true)]
    [InlineData(ErpRole.WarehouseManager, Permission.ReadAuditLog, false)]
    [InlineData(ErpRole.WarehouseManager, Permission.ReadCostPrice, true)]
    [InlineData(ErpRole.SalesRep, Permission.ReadCostPrice, false)]
    [InlineData(ErpRole.HrManager, Permission.ReadSalary, true)]
    [InlineData(ErpRole.SalesRep, Permission.ReadSalary, false)]
    [InlineData(ErpRole.SalesRep, Permission.AdjustStock, false)]
    public void The_policy_grants_each_role_exactly_what_the_matrix_assumes(
        ErpRole role, Permission permission, bool expected)
    {
        AccessPolicy.PermissionsForRole(role).Contains(permission).Should().Be(expected);
    }

    [Fact]
    public void An_unauthenticated_caller_holds_no_permissions_at_all()
    {
        var policy = new AccessPolicy();

        policy.PermissionsFor(ErpCaller.Anonymous).Should().BeEmpty();

        foreach (var permission in Enum.GetValues<Permission>())
        {
            policy.IsAllowed(ErpCaller.Anonymous, permission).Should().BeFalse();
        }
    }
}
