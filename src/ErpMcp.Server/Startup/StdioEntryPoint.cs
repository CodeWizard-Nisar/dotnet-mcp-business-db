using ErpMcp.Domain;
using ErpMcp.Security;
using ErpMcp.Server.Configuration;
using Microsoft.Extensions.Configuration;
using Serilog;
using Serilog.Settings.Configuration;
using Serilog.Events;
using AuthOptions = ErpMcp.Server.Configuration.AuthenticationOptions;

namespace ErpMcp.Server.Startup;

/// <summary>
/// The <c>--stdio</c> transport, for a desktop client that launches this server as a child
/// process and talks to it over its standard input and output.
/// <para>
/// There is no HTTP request to carry an API key, so the caller is fixed for the life of the
/// process by <c>Erp:Authentication:StdioUsername</c>: one entry in the client's config per demo
/// user. Everything after that point is identical to the HTTP server — the same tools, the same
/// policy layer, the same audit log — because the access rules are SDK request filters rather
/// than ASP.NET middleware.
/// </para>
/// </summary>
public static class StdioEntryPoint
{
    /// <summary>The flag that selects this transport.</summary>
    public const string Flag = "--stdio";

    public static bool IsRequested(string[] args) =>
        args.Contains(Flag, StringComparer.OrdinalIgnoreCase);

    public static async Task<int> RunAsync(string[] args)
    {
        var builder = Host.CreateApplicationBuilder(args);

        // stdout belongs to the protocol. A single log line written there would corrupt the
        // JSON-RPC stream and the client would drop the connection, so every sink goes to stderr.
        //
        // Clearing the providers first is the part that is easy to miss: the host installs a
        // console logger of its own that writes to stdout, and adding Serilog alongside it does
        // not take it away, so every log line would go to both streams. Only the copy on stdout
        // would be corrupting, and only over this transport, which is why it has to be removed
        // here rather than trusted to the Serilog configuration.
        builder.Logging.ClearProviders();

        // Levels come from "SerilogStdio", which deliberately declares no sink. Reading the
        // ordinary "Serilog" section here would add its console sink — the one that writes to
        // stdout — on top of the stderr sink below, and every line would go to both streams.
        // Where the output goes is not a setting over this transport: it is a protocol
        // requirement, so it lives in code where configuration cannot contradict it.
        builder.Services.AddSerilog((services, configuration) => configuration
            .ReadFrom.Configuration(builder.Configuration, new ConfigurationReaderOptions { SectionName = "SerilogStdio" })
            .ReadFrom.Services(services)
            .WriteTo.Console(
                standardErrorFromLevel: LogEventLevel.Verbose,
                outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}"));

        builder.Services.AddErpDatabase(builder.Configuration);

        builder.Services.AddSingleton<IAccessPolicy, AccessPolicy>();
        builder.Services.AddScoped<IApiKeyAuthenticator, ApiKeyAuthenticator>();

        // Resolved once below, after the database is ready, and then returned for every call.
        builder.Services.AddSingleton<StdioCallerAccessor>();
        builder.Services.AddSingleton<IErpCallerAccessor>(sp => sp.GetRequiredService<StdioCallerAccessor>());

        builder.Services
            .AddErpMcpServer(builder.Configuration)
            .WithStdioServerTransport();

        var host = builder.Build();

        var username = builder.Configuration
            .GetSection(AuthOptions.SectionName)
            .Get<AuthOptions>()?.StdioUsername;

        if (string.IsNullOrWhiteSpace(username))
        {
            Log.Fatal(
                "{Setting} is not set. Running over stdio means every call is made as one fixed user, "
                + "so that user has to be named. Set the {Variable} environment variable, for example to 'admin'.",
                $"{AuthOptions.SectionName}:StdioUsername",
                "Erp__Authentication__StdioUsername");

            await Log.CloseAndFlushAsync();
            return 1;
        }

        await SeedRunner.RunAsync(host.Services);

        using (var scope = host.Services.CreateScope())
        {
            var authenticator = scope.ServiceProvider.GetRequiredService<IApiKeyAuthenticator>();
            var caller = await authenticator.ResolveByUsernameAsync(username);

            if (caller is null)
            {
                Log.Fatal("No user named {Username} exists, so this server has nobody to act as.", username);
                await Log.CloseAndFlushAsync();
                return 1;
            }

            host.Services.GetRequiredService<StdioCallerAccessor>().Caller = caller;

            Log.Information(
                "Serving MCP over stdio as {Username} ({Roles}).",
                caller.Username,
                caller.Roles.Count == 0 ? "no roles" : string.Join(", ", caller.Roles));
        }

        await host.RunAsync();
        return 0;
    }
}

/// <summary>
/// Holds the one caller a stdio process acts as. Assigned once during startup, before the
/// transport begins reading, and never again.
/// </summary>
public sealed class StdioCallerAccessor : IErpCallerAccessor
{
    public ErpCaller Caller { get; set; } = ErpCaller.Anonymous;
}
