using System.Net;
using ErpMcp.Tests.Infrastructure;

namespace ErpMcp.Tests;

public sealed class HealthEndpointTests : IAsyncLifetime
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

    [Fact]
    public async Task Health_reports_healthy_once_the_database_is_reachable()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/health");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Be("Healthy");
    }

    [Fact]
    public async Task Root_describes_the_server()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync("/");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().Contain("ErpMcp");
    }
}
