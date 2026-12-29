namespace ErpMcp.Server.Startup;

/// <summary>
/// The <c>--health-check</c> flag, which calls this server's own <c>/health</c> endpoint and sets
/// the exit code from the answer.
/// <para>
/// Docker needs a command for <c>HEALTHCHECK</c>, and the ASP.NET runtime image ships no curl or
/// wget. Rather than install one — more to build, more to patch, a larger image — the server
/// checks itself with the HTTP client it already has.
/// </para>
/// </summary>
public static class HealthCheckClient
{
    public const string Flag = "--health-check";

    public static bool IsRequested(string[] args) =>
        args.Contains(Flag, StringComparer.OrdinalIgnoreCase);

    public static async Task<int> RunAsync()
    {
        // ASPNETCORE_HTTP_PORTS may list several ports; the first is the one to ask.
        var port = (Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS") ?? "8080")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? "8080";

        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };

        try
        {
            using var response = await client.GetAsync($"http://localhost:{port}/health");
            var body = await response.Content.ReadAsStringAsync();

            if (response.IsSuccessStatusCode)
            {
                return 0;
            }

            await Console.Error.WriteLineAsync($"Health check failed: HTTP {(int)response.StatusCode}. {body}");
            return 1;
        }
        catch (Exception ex)
        {
            await Console.Error.WriteLineAsync($"Health check failed: {ex.Message}");
            return 1;
        }
    }
}
