using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ErpMcp.Server.Admin;
using ErpMcp.Tests.Infrastructure;

namespace ErpMcp.Tests;

/// <summary>
/// The admin REST API behind the dashboard. The first thing asserted is who cannot reach it:
/// an audit trail that any authenticated user can read is not much of a control.
/// </summary>
public sealed class AdminApiTests : IAsyncLifetime
{
    private ErpServerFixture _server = null!;

    public async ValueTask InitializeAsync()
    {
        _server = new ErpServerFixture();
        await _server.InitializeAsync();
    }

    public async ValueTask DisposeAsync() => await _server.DisposeAsync();

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Calls the MCP endpoint with a raw key, to see whether that key still authenticates.</summary>
    private async Task<HttpStatusCode> McpStatusWithKeyAsync(string apiKey)
    {
        using var client = _server.Factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", apiKey);

        using var request = new HttpRequestMessage(HttpMethod.Post, "/")
        {
            Content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method = "tools/list" }),
        };

        // Streamable HTTP answers with either JSON or an SSE stream, and refuses a request that
        // does not say it can read both.
        request.Headers.Accept.ParseAdd("application/json, text/event-stream");
        request.Headers.Add("MCP-Protocol-Version", "2025-06-18");

        using var response = await client.SendAsync(request);
        return response.StatusCode;
    }

    private async Task<T> GetAsync<T>(string username, string path)
    {
        using var client = _server.Factory.CreateClientFor(username);
        var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK, "GET {0} as {1}", path, username);
        return (await response.Content.ReadFromJsonAsync<T>(Json))!;
    }

    // ---------- who may reach it ----------

    [Theory]
    [InlineData("/api/admin/audit")]
    [InlineData("/api/admin/permissions")]
    [InlineData("/api/admin/users")]
    [InlineData("/api/admin/overview")]
    public async Task Every_route_refuses_an_anonymous_caller(string path)
    {
        using var client = _server.Factory.CreateClient();

        var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("wh.manager", "/api/admin/audit")]
    [InlineData("hr.manager", "/api/admin/permissions")]
    [InlineData("sales.rep", "/api/admin/users")]
    [InlineData("sales.rep", "/api/admin/overview")]
    public async Task A_valid_key_without_the_admin_role_is_refused(string username, string path)
    {
        using var client = _server.Factory.CreateClientFor(username);

        var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden,
            "{0} is authenticated but is not an admin", username);
    }

    [Fact]
    public async Task A_non_admin_cannot_rotate_anyones_key()
    {
        using var client = _server.Factory.CreateClientFor("sales.rep");

        var response = await client.PostAsync("/api/admin/users/1/rotate-key", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ---------- audit ----------

    [Fact]
    public async Task The_audit_route_pages_newest_first()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        for (var i = 0; i < 5; i++)
        {
            await sales.CallRawAsync("search_products", new { limit = 1 });
        }

        var firstPage = await GetAsync<PagedResult<AuditEntryView>>("admin", "/api/admin/audit?page=1&pageSize=2");

        firstPage.Items.Should().HaveCount(2);
        firstPage.Page.Should().Be(1);
        firstPage.PageSize.Should().Be(2);
        firstPage.Total.Should().BeGreaterThanOrEqualTo(5);
        firstPage.TotalPages.Should().Be((int)Math.Ceiling(firstPage.Total / 2.0));
        firstPage.Items.Select(e => e.OccurredAt).Should().BeInDescendingOrder();

        var secondPage = await GetAsync<PagedResult<AuditEntryView>>("admin", "/api/admin/audit?page=2&pageSize=2");
        secondPage.Items.Select(e => e.Id).Should().NotIntersectWith(firstPage.Items.Select(e => e.Id));
    }

    [Fact]
    public async Task The_audit_route_filters_by_user_tool_and_status()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await using var hr = await _server.ConnectAsync("hr.manager");

        await sales.CallRawAsync("search_products", new { limit = 1 });
        await sales.CallRawAsync("list_employees");                       // denied
        await hr.CallRawAsync("list_employees", new { limit = 1 });       // allowed

        var byUser = await GetAsync<PagedResult<AuditEntryView>>("admin", "/api/admin/audit?username=sales.rep");
        byUser.Items.Should().NotBeEmpty();
        byUser.Items.Should().AllSatisfy(e => e.Username.Should().Be("sales.rep"));

        var byTool = await GetAsync<PagedResult<AuditEntryView>>("admin", "/api/admin/audit?toolName=list_employees");
        byTool.Items.Should().HaveCount(2, "one caller was allowed and one refused");

        var denied = await GetAsync<PagedResult<AuditEntryView>>("admin", "/api/admin/audit?status=Denied");
        denied.Items.Should().ContainSingle().Which.Username.Should().Be("sales.rep");
    }

    [Fact]
    public async Task An_unknown_status_is_a_validation_problem_not_a_server_error()
    {
        using var client = _server.Factory.CreateClientFor("admin");

        var response = await client.GetAsync("/api/admin/audit?status=Nonsense");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Nonsense").And.Contain("Denied");
    }

    [Fact]
    public async Task A_page_size_beyond_the_cap_is_clamped_rather_than_honoured()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await sales.CallRawAsync("search_products", new { limit = 1 });

        var page = await GetAsync<PagedResult<AuditEntryView>>("admin", "/api/admin/audit?pageSize=100000");

        page.PageSize.Should().Be(200);
    }

    [Fact]
    public async Task The_filter_options_come_from_the_log_itself()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await sales.CallRawAsync("search_products", new { limit = 1 });

        var options = await GetAsync<AuditFilterOptions>("admin", "/api/admin/audit/filters");

        options.Usernames.Should().Contain("sales.rep");
        options.ToolNames.Should().Contain("search_products");
        options.Statuses.Should().Contain(["Success", "Denied", "PreviewOnly", "RateLimited", "Error"]);
    }

    // ---------- permission matrix ----------

    [Fact]
    public async Task The_matrix_covers_every_role_and_every_tool()
    {
        var matrix = await GetAsync<PermissionMatrix>("admin", "/api/admin/permissions");

        matrix.Roles.Select(r => r.Role).Should().BeEquivalentTo(
            ["Admin", "WarehouseManager", "HrManager", "SalesRep"]);

        matrix.Tools.Should().HaveCount(13);
        matrix.Cells.Should().HaveCount(matrix.Roles.Count * matrix.Tools.Count,
            "every role must have a verdict for every tool, with no gaps to interpret");
    }

    [Theory]
    [InlineData("Admin", "get_audit_log", "allowed")]
    [InlineData("SalesRep", "get_audit_log", "denied")]
    [InlineData("SalesRep", "list_employees", "denied")]
    [InlineData("SalesRep", "search_products", "masked")]
    [InlineData("WarehouseManager", "search_products", "allowed")]
    [InlineData("HrManager", "list_employees", "allowed")]
    [InlineData("WarehouseManager", "adjust_stock", "allowed")]
    [InlineData("HrManager", "adjust_stock", "denied")]
    public async Task The_matrix_reports_the_access_the_server_actually_applies(
        string role, string tool, string expected)
    {
        var matrix = await GetAsync<PermissionMatrix>("admin", "/api/admin/permissions");

        matrix.Cells.Single(c => c.Role == role && c.Tool == tool)
            .Access.Should().Be(expected);
    }

    [Fact]
    public async Task A_masked_cell_names_the_fields_that_would_be_withheld()
    {
        var matrix = await GetAsync<PermissionMatrix>("admin", "/api/admin/permissions");

        matrix.Cells.Single(c => c.Role == "SalesRep" && c.Tool == "search_products")
            .MaskedFields.Should().BeEquivalentTo(["costPrice"]);

        matrix.Cells.Single(c => c.Role == "Admin" && c.Tool == "search_products")
            .MaskedFields.Should().BeEmpty();
    }

    [Fact]
    public async Task The_matrix_describes_the_row_limits_each_role_lives_under()
    {
        var matrix = await GetAsync<PermissionMatrix>("admin", "/api/admin/permissions");

        matrix.Roles.Single(r => r.Role == "Admin").RowScope.Should().BeNull();
        matrix.Roles.Single(r => r.Role == "SalesRep").RowScope.Should().Contain("own sales orders");
        matrix.Roles.Single(r => r.Role == "WarehouseManager").RowScope.Should().Contain("warehouses");

        // An HR manager is warehouse-scoped like any non-admin, but no HR tool reads a warehouse,
        // so saying so here would be true of the user and meaningless about their work.
        matrix.Roles.Single(r => r.Role == "HrManager").RowScope.Should().BeNull();

        // Per cell, the limit is reported only against tools it actually narrows.
        matrix.Cells.Single(c => c.Role == "SalesRep" && c.Tool == "list_sales_orders")
            .RowScope.Should().Contain("own sales orders");
        matrix.Cells.Single(c => c.Role == "SalesRep" && c.Tool == "search_products")
            .RowScope.Should().BeNull();
        matrix.Cells.Single(c => c.Role == "WarehouseManager" && c.Tool == "get_stock_levels")
            .RowScope.Should().Contain("warehouses");
        matrix.Cells.Single(c => c.Role == "Admin" && c.Tool == "get_stock_levels")
            .RowScope.Should().BeNull("an admin is not scoped to any warehouse");
    }

    [Fact]
    public async Task Write_tools_are_marked_as_writes()
    {
        var matrix = await GetAsync<PermissionMatrix>("admin", "/api/admin/permissions");

        matrix.Tools.Where(t => t.IsWrite).Select(t => t.Name).Should().BeEquivalentTo(
            ["adjust_stock", "create_purchase_order", "approve_leave_request"]);
    }

    // ---------- users ----------

    [Fact]
    public async Task The_user_list_shows_roles_and_scopes_but_no_key_material()
    {
        var users = await GetAsync<List<UserView>>("admin", "/api/admin/users");

        users.Select(u => u.Username).Should().BeEquivalentTo(
            ["admin", "wh.manager", "hr.manager", "sales.rep"]);

        users.Single(u => u.Username == "wh.manager").Warehouses.Should().BeEquivalentTo(["WH1", "WH2"]);
        users.Single(u => u.Username == "hr.manager").Roles.Should().BeEquivalentTo(["HrManager"]);
        users.Should().AllSatisfy(u => u.IsActive.Should().BeTrue());

        // The prefix is stored in clear to find the row; the rest of the key is not stored at all.
        users.Should().AllSatisfy(u => u.ApiKeyPrefix.Should().StartWith("erpk_").And.HaveLength(12));
    }

    [Fact]
    public async Task Rotating_a_key_returns_a_working_key_and_retires_the_old_one()
    {
        var oldKey = _server.Factory.ApiKeyFor("sales.rep");
        var users = await GetAsync<List<UserView>>("admin", "/api/admin/users");
        var salesRep = users.Single(u => u.Username == "sales.rep");

        using var admin = _server.Factory.CreateClientFor("admin");
        var response = await admin.PostAsync($"/api/admin/users/{salesRep.Id}/rotate-key", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var rotated = (await response.Content.ReadFromJsonAsync<RotatedKey>(Json))!;

        rotated.Username.Should().Be("sales.rep");
        rotated.ApiKey.Should().StartWith("erpk_").And.NotBe(oldKey);

        // The new key works, and the old one no longer authenticates.
        (await McpStatusWithKeyAsync(rotated.ApiKey)).Should().Be(HttpStatusCode.OK);
        (await McpStatusWithKeyAsync(oldKey)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Rotating_a_key_for_a_user_who_does_not_exist_is_a_clean_404()
    {
        using var admin = _server.Factory.CreateClientFor("admin");

        var response = await admin.PostAsync("/api/admin/users/999999/rotate-key", content: null);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ---------- overview ----------

    [Fact]
    public async Task The_overview_counts_the_window_and_includes_quiet_days()
    {
        await using var sales = await _server.ConnectAsync("sales.rep");
        await sales.CallRawAsync("search_products", new { limit = 1 });
        await sales.CallRawAsync("list_employees");                        // denied
        await sales.CallRawAsync("get_stock_levels", new { limit = 1 });

        var overview = await GetAsync<Overview>("admin", "/api/admin/overview?days=7");

        overview.Days.Should().Be(7);
        overview.CallsPerDay.Should().HaveCount(7, "a chart that skips empty days makes a gap look like activity");
        overview.CallsPerDay.Select(d => d.Date).Should().BeInAscendingOrder();
        overview.CallsPerDay.Last().Total.Should().BeGreaterThanOrEqualTo(3);
        overview.CallsPerDay.Last().Denied.Should().BeGreaterThanOrEqualTo(1);

        overview.TotalCalls.Should().BeGreaterThanOrEqualTo(3);
        overview.DeniedCalls.Should().BeGreaterThanOrEqualTo(1);
        overview.DeniedPerRole.Should().ContainSingle().Which.Role.Should().Be("SalesRep");
        overview.BusiestTools.Should().NotBeEmpty();
    }

    [Fact]
    public async Task The_overview_window_is_clamped_to_something_a_chart_can_show()
    {
        (await GetAsync<Overview>("admin", "/api/admin/overview?days=100000")).Days.Should().Be(90);
        (await GetAsync<Overview>("admin", "/api/admin/overview?days=0")).Days.Should().Be(1);
    }

    [Fact]
    public async Task Preview_and_confirmed_writes_are_counted_separately()
    {
        await using var warehouse = await _server.ConnectAsync("wh.manager");

        await warehouse.CallRawAsync("adjust_stock", new
        {
            productId = 1, warehouseCode = "WH1", quantityDelta = 2, reason = "Preview",
        });
        await warehouse.CallRawAsync("adjust_stock", new
        {
            productId = 1, warehouseCode = "WH1", quantityDelta = 2, reason = "Confirm", confirm = true,
        });

        var overview = await GetAsync<Overview>("admin", "/api/admin/overview?days=2");

        overview.PreviewCalls.Should().Be(1);
        overview.TotalCalls.Should().BeGreaterThanOrEqualTo(2);
    }
}
