using ErpMcp.Tests.Infrastructure;

namespace ErpMcp.Tests;

/// <summary>
/// Boots the server once and shares it across a test class. Every test connects its own MCP
/// client, so one test's session cannot affect another's.
/// </summary>
public sealed class ErpServerFixture : IAsyncLifetime
{
    public ErpServerFactory Factory { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        Factory = new ErpServerFactory();
        await Factory.InitializeAsync();
    }

    public ValueTask DisposeAsync()
    {
        Factory.Dispose();
        return ValueTask.CompletedTask;
    }

    public Task<McpTestClient> ConnectAsync(string username) => McpTestClient.ConnectAsync(Factory, username);
}
