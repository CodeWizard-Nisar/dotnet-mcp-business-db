using System.Diagnostics;
using System.Text.Json;
using ErpMcp.Server.Startup;

namespace ErpMcp.Tests;

/// <summary>
/// The <c>--stdio</c> transport, exercised by launching the real server as a child process and
/// talking JSON-RPC to it — the same thing a desktop client does.
/// <para>
/// The assertion that matters most is not that a tool answers: it is that <b>nothing but
/// JSON-RPC</b> reaches stdout. A single stray log line there corrupts the stream and the client
/// drops the connection, and nothing in the HTTP tests could ever catch it.
/// </para>
/// </summary>
public sealed class StdioTransportTests
{
    [Theory]
    [InlineData(new[] { "--stdio" }, true)]
    [InlineData(new[] { "--STDIO" }, true)]
    [InlineData(new[] { "--urls", "http://localhost:5280", "--stdio" }, true)]
    [InlineData(new string[] { }, false)]
    [InlineData(new[] { "--stdioish" }, false)]
    public void The_stdio_flag_is_recognised(string[] args, bool expected) =>
        StdioEntryPoint.IsRequested(args).Should().Be(expected);

    [Theory]
    [InlineData(new[] { "--health-check" }, true)]
    [InlineData(new string[] { }, false)]
    public void The_health_check_flag_is_recognised(string[] args, bool expected) =>
        HealthCheckClient.IsRequested(args).Should().Be(expected);

    [Fact]
    public async Task Without_a_username_the_server_refuses_to_start_rather_than_serving_as_nobody()
    {
        using var server = StdioServer.Start(username: null);

        var exited = server.Process.WaitForExit(TimeSpan.FromSeconds(60));

        exited.Should().BeTrue("the server should give up rather than wait for requests it cannot answer");
        server.Process.ExitCode.Should().NotBe(0);
        (await server.ReadAllErrorAsync()).Should().Contain("StdioUsername");
    }

    [Fact]
    public async Task A_full_session_works_and_stdout_carries_nothing_but_json()
    {
        using var server = StdioServer.Start("sales.rep");

        var initialize = await server.RequestAsync(1, "initialize", new
        {
            protocolVersion = "2025-06-18",
            capabilities = new { },
            clientInfo = new { name = "ErpMcp.Tests", version = "1.0" },
        });

        initialize.GetProperty("result").GetProperty("serverInfo")
            .GetProperty("name").GetString().Should().Be("erp-mcp");

        await server.NotifyAsync("notifications/initialized");

        var tools = await server.RequestAsync(2, "tools/list", new { });
        var names = tools.GetProperty("result").GetProperty("tools")
            .EnumerateArray().Select(t => t.GetProperty("name").GetString()).Order(StringComparer.Ordinal);

        names.Should().BeEquivalentTo(
            ["get_sales_order", "get_sales_summary", "get_stock_levels", "list_sales_orders", "search_products"],
            "a sales rep sees the same five tools over stdio as over HTTP");

        // Column masking still applies: the policy layer is transport-independent by design.
        var call = await server.RequestAsync(3, "tools/call", new
        {
            name = "search_products",
            arguments = new { limit = 2 },
        });

        var products = call.GetProperty("result").GetProperty("structuredContent").GetProperty("products");
        products.GetArrayLength().Should().Be(2);
        products[0].GetProperty("costPrice").ValueKind.Should().Be(JsonValueKind.Null);
        products[0].GetProperty("masked").GetBoolean().Should().BeTrue();

        // And so does tool-level access control.
        var denied = await server.RequestAsync(4, "tools/call", new
        {
            name = "list_employees",
            arguments = new { },
        });

        denied.GetProperty("result").GetProperty("isError").GetBoolean().Should().BeTrue();
        denied.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()
            .Should().Contain("Access denied");

        server.EveryStdoutLineWasJson.Should().BeTrue(
            "stdout belongs to the protocol; a log line there would corrupt the stream");
    }

    [Fact]
    public async Task The_demo_api_keys_are_never_written_to_stdout()
    {
        using var server = StdioServer.Start("admin");

        await server.RequestAsync(1, "initialize", new
        {
            protocolVersion = "2025-06-18",
            capabilities = new { },
            clientInfo = new { name = "ErpMcp.Tests", version = "1.0" },
        });

        server.Stdout.Should().NotContain("erpk_", "the keys belong in the log, which is stderr");
        (await server.ReadAllErrorAsync()).Should().Contain("Serving MCP over stdio as admin");
    }
}

/// <summary>Launches the built server over stdio and speaks line-delimited JSON-RPC to it.</summary>
internal sealed class StdioServer : IDisposable
{
    private readonly List<string> _stdout = [];
    private readonly List<string> _stderr = [];
    private readonly string _databasePath;
    private bool _everyLineWasJson = true;

    public required Process Process { get; init; }

    public string Stdout => string.Join("\n", _stdout);

    public bool EveryStdoutLineWasJson => _everyLineWasJson;

    private StdioServer(string databasePath) => _databasePath = databasePath;

    public static StdioServer Start(string? username)
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"erpmcp-stdio-{Guid.NewGuid():N}.db");

        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(ServerAssemblyPath)!,
        };

        startInfo.ArgumentList.Add(ServerAssemblyPath);
        startInfo.ArgumentList.Add(StdioEntryPoint.Flag);

        // Set explicitly rather than inherited: a desktop client passes its own environment too.
        startInfo.Environment["Erp__Database__ConnectionString"] = $"Data Source={databasePath}";
        startInfo.Environment["Erp__Database__Provider"] = "Sqlite";

        if (username is not null)
        {
            startInfo.Environment["Erp__Authentication__StdioUsername"] = username;
        }
        else
        {
            startInfo.Environment.Remove("Erp__Authentication__StdioUsername");
        }

        var server = new StdioServer(databasePath)
        {
            Process = Process.Start(startInfo) ?? throw new InvalidOperationException("The server did not start."),
        };

        server.Process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (server._stderr)
                {
                    server._stderr.Add(e.Data);
                }
            }
        };
        server.Process.BeginErrorReadLine();

        return server;
    }

    /// <summary>
    /// The published server next to the test assembly's own output. Both projects build into
    /// <c>bin/{configuration}/{framework}</c>, so the path is derived from this assembly's rather
    /// than hard-coded.
    /// </summary>
    private static string ServerAssemblyPath
    {
        get
        {
            var testDirectory = new DirectoryInfo(AppContext.BaseDirectory);
            var framework = testDirectory.Name;
            var configuration = testDirectory.Parent!.Name;

            var repositoryRoot = testDirectory.Parent!.Parent!.Parent!.Parent!.Parent!;
            var path = Path.Combine(
                repositoryRoot.FullName, "src", "ErpMcp.Server", "bin", configuration, framework, "ErpMcp.Server.dll");

            File.Exists(path).Should().BeTrue(
                "the stdio tests run the built server; expected it at {0}", path);

            return path;
        }
    }

    public async Task<JsonElement> RequestAsync(int id, string method, object parameters)
    {
        await SendAsync(new { jsonrpc = "2.0", id, method, @params = parameters });
        return await ReadAsync();
    }

    public Task NotifyAsync(string method) =>
        SendAsync(new { jsonrpc = "2.0", method });

    private async Task SendAsync(object message)
    {
        await Process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(message));
        await Process.StandardInput.FlushAsync();
    }

    private async Task<JsonElement> ReadAsync()
    {
        // Generous: the first read includes the server's migrate-and-seed on a fresh database.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));

        var line = await Process.StandardOutput.ReadLineAsync(timeout.Token)
            ?? throw new InvalidOperationException(
                $"The server closed stdout. stderr was:\n{string.Join("\n", _stderr)}");

        _stdout.Add(line);

        try
        {
            return JsonSerializer.Deserialize<JsonElement>(line);
        }
        catch (JsonException)
        {
            _everyLineWasJson = false;
            throw new InvalidOperationException($"stdout carried something that is not JSON: {line}");
        }
    }

    public async Task<string> ReadAllErrorAsync()
    {
        // Give the process a moment to flush whatever it was writing when it gave up.
        await Task.Delay(500);

        lock (_stderr)
        {
            return string.Join("\n", _stderr);
        }
    }

    public void Dispose()
    {
        try
        {
            if (!Process.HasExited)
            {
                Process.StandardInput.Close();
                if (!Process.WaitForExit(TimeSpan.FromSeconds(20)))
                {
                    Process.Kill(entireProcessTree: true);
                }
            }
        }
        catch (InvalidOperationException)
        {
            // Already gone.
        }

        Process.Dispose();

        foreach (var path in new[] { _databasePath, $"{_databasePath}-shm", $"{_databasePath}-wal" })
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // A temp file left behind is not worth failing a test over.
            }
        }
    }
}
