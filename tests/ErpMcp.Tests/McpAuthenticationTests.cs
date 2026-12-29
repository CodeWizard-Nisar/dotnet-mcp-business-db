using System.Net;
using System.Net.Http.Json;
using ErpMcp.Tests.Infrastructure;

namespace ErpMcp.Tests;

/// <summary>
/// Everything that must hold before a single tool runs: a request without a valid key never
/// reaches the MCP endpoint, and the health endpoint stays open.
/// </summary>
public sealed class McpAuthenticationTests : IAsyncLifetime
{
    private ErpServerFactory _factory = null!;

    public async ValueTask InitializeAsync()
    {
        _factory = new ErpServerFactory();
        await _factory.InitializeAsync();
    }

    public ValueTask DisposeAsync()
    {
        _factory.Dispose();
        return ValueTask.CompletedTask;
    }

    private static readonly object ToolsListRequest = new
    {
        jsonrpc = "2.0",
        id = 1,
        method = "tools/list",
    };

    [Fact]
    public async Task A_request_without_an_api_key_is_rejected()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsJsonAsync("/", ToolsListRequest);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("erpk_this-key-does-not-exist-at-all")]
    [InlineData("not-even-the-right-shape")]
    [InlineData("")]
    public async Task A_request_with_a_bad_api_key_is_rejected(string key)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", key);

        var response = await client.PostAsJsonAsync("/", ToolsListRequest);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_rejection_does_not_say_why_the_key_failed()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", "erpk_this-key-does-not-exist-at-all");

        var response = await client.PostAsJsonAsync("/", ToolsListRequest);
        var body = await response.Content.ReadAsStringAsync();

        // Nothing that would help someone work out whether a key exists, is expired or is disabled.
        body.Should().NotContainAny("unknown", "expired", "deactivated", "not found", "hash");
    }

    [Fact]
    public async Task A_valid_api_key_reaches_the_mcp_endpoint()
    {
        await using var client = await McpTestClient.ConnectAsync(_factory, "admin");

        var tools = await client.ListToolNamesAsync();

        tools.Should().NotBeEmpty();
    }

    [Fact]
    public async Task The_health_endpoint_stays_open_to_anonymous_callers()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task One_users_key_resolves_to_that_user_and_no_other()
    {
        await using var asSalesRep = await McpTestClient.ConnectAsync(_factory, "sales.rep");
        await using var asHrManager = await McpTestClient.ConnectAsync(_factory, "hr.manager");

        var salesRep = await asSalesRep.ReadResourceAsync<WhoAmI>("erp://whoami");
        var hrManager = await asHrManager.ReadResourceAsync<WhoAmI>("erp://whoami");

        salesRep.Username.Should().Be("sales.rep");
        hrManager.Username.Should().Be("hr.manager");
    }
}

/// <summary>Mirrors the <c>erp://whoami</c> payload for assertions.</summary>
public sealed record WhoAmI(
    string Username,
    string DisplayName,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    bool AllWarehouses,
    IReadOnlyList<int> WarehouseIds,
    bool OwnSalesOrdersOnly,
    bool CanSeeCostPrice,
    bool CanSeeSalary);
