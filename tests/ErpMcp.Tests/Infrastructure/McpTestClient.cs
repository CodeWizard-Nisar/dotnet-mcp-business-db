using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace ErpMcp.Tests.Infrastructure;

/// <summary>
/// A real MCP client speaking Streamable HTTP to the in-memory server, so the tests exercise the
/// same protocol path a desktop client uses rather than calling the tool methods directly.
/// </summary>
public sealed class McpTestClient : IAsyncDisposable
{
    private readonly McpClient _client;
    private readonly HttpClient _httpClient;

    private McpTestClient(McpClient client, HttpClient httpClient)
    {
        _client = client;
        _httpClient = httpClient;
    }

    public static async Task<McpTestClient> ConnectAsync(ErpServerFactory factory, string username)
    {
        var httpClient = factory.CreateClientFor(username);

        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri(httpClient.BaseAddress!, "/"),
                TransportMode = HttpTransportMode.StreamableHttp,
                Name = $"erp-test-{username}",
            },
            httpClient);

        var client = await McpClient.CreateAsync(transport);
        return new McpTestClient(client, httpClient);
    }

    public async Task<IList<McpClientTool>> ListToolsAsync() => await _client.ListToolsAsync();

    public async Task<IList<string>> ListToolNamesAsync() =>
        [.. (await _client.ListToolsAsync()).Select(t => t.Name).Order(StringComparer.Ordinal)];

    public async Task<CallToolResult> CallRawAsync(string tool, object? arguments = null) =>
        await _client.CallToolAsync(tool, ToArguments(arguments));

    /// <summary>Calls a tool and deserialises its structured content. Throws when the tool errored.</summary>
    public async Task<T> CallAsync<T>(string tool, object? arguments = null)
    {
        var result = await _client.CallToolAsync(tool, ToArguments(arguments));

        if (result.IsError is true)
        {
            throw new InvalidOperationException($"Tool '{tool}' returned an error: {TextOf(result)}");
        }

        var structured = result.StructuredContent
            ?? throw new InvalidOperationException($"Tool '{tool}' returned no structured content.");

        return structured.Deserialize<T>(JsonOptions)
            ?? throw new InvalidOperationException($"Tool '{tool}' structured content did not deserialise.");
    }

    /// <summary>Calls a tool expecting failure, and returns the error text shown to the model.</summary>
    public async Task<string> CallExpectingErrorAsync(string tool, object? arguments = null)
    {
        var result = await _client.CallToolAsync(tool, ToArguments(arguments));

        if (result.IsError is not true)
        {
            throw new InvalidOperationException($"Tool '{tool}' unexpectedly succeeded.");
        }

        return TextOf(result);
    }

    public async Task<IList<McpClientResource>> ListResourcesAsync() => await _client.ListResourcesAsync();

    /// <summary>Reads a resource and deserialises its JSON body.</summary>
    public async Task<T> ReadResourceAsync<T>(string uri)
    {
        var result = await _client.ReadResourceAsync(uri);
        var text = result.Contents.OfType<TextResourceContents>().First().Text;
        return JsonSerializer.Deserialize<T>(text, JsonOptions)!;
    }

    public async Task<string> ReadResourceTextAsync(string uri)
    {
        var result = await _client.ReadResourceAsync(uri);
        return result.Contents.OfType<TextResourceContents>().First().Text;
    }

    public async ValueTask DisposeAsync()
    {
        await _client.DisposeAsync();
        _httpClient.Dispose();
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static Dictionary<string, object?> ToArguments(object? arguments)
    {
        if (arguments is null)
        {
            return [];
        }

        if (arguments is Dictionary<string, object?> ready)
        {
            return ready;
        }

        var json = JsonSerializer.SerializeToElement(arguments, JsonOptions);
        return json.EnumerateObject().ToDictionary(p => p.Name, object? (p) => p.Value);
    }

    private static string TextOf(CallToolResult result) =>
        string.Join(" ", result.Content.OfType<TextContentBlock>().Select(c => c.Text));
}
