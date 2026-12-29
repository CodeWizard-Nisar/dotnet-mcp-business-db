using ErpMcp.Server.Configuration;
using ErpMcp.Server.Resources;
using ErpMcp.Server.Tools;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;

namespace ErpMcp.Server.Startup;

public static class McpRegistration
{
    /// <summary>
    /// Registers the MCP server, its tool types and its resources. Transport-independent, so the
    /// stdio entry point registers exactly the same primitives.
    /// </summary>
    public static IMcpServerBuilder AddErpMcpServer(this IServiceCollection services, IConfiguration configuration)
    {
        // Resolved from the SDK's own registered tools, so the permission map cannot fall behind
        // the tools that actually exist.
        services.AddSingleton<ToolPermissions>();
        services.AddSingleton<IAuditLogWriter, AuditLogWriter>();

        services.AddOptions<RateLimitOptions>()
            .Bind(configuration.GetSection(RateLimitOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        // One counter for the whole process, so the budget follows the caller rather than the
        // connection they happen to be using.
        services.AddSingleton<IErpRateLimiter, FixedWindowRateLimiter>();

        return services.AddMcpServer(options =>
            {
                options.ServerInfo = new Implementation
                {
                    Name = "erp-mcp",
                    Title = "ErpMcp business database",
                    Version = typeof(McpRegistration).Assembly.GetName().Version?.ToString(3) ?? "1.0.0",
                };

                options.ServerInstructions =
                    "Tools over a small business database covering inventory, purchasing, sales and HR. " +
                    "Read the erp://whoami resource first: the calling user's roles decide which tools " +
                    "are listed, which rows come back, and whether cost price and salary are visible. " +
                    "A field you may not see is returned as null with masked set to true. " +
                    "Results are capped; check totalMatches and truncated before concluding a list is complete. " +
                    "A tool that changes data does nothing until it is called with confirm set to true: call it " +
                    "once to get a preview, show that to the person, and only then call it again with confirm.";
            })
            .WithTools<InventoryTools>()
            .WithTools<PurchasingTools>()
            .WithTools<SalesTools>()
            .WithTools<HrTools>()
            .WithTools<AuditTools>()
            .WithResources<ErpResources>()
            .WithErpAccessControl();
    }

    /// <summary>
    /// Adds the Streamable HTTP transport. Stateless is the SDK's current default and the right
    /// fit here: every tool call is a self-contained request authenticated by its own API key, and
    /// nothing the server does needs to push unsolicited notifications to a client.
    /// </summary>
    public static IMcpServerBuilder WithErpHttpTransport(this IMcpServerBuilder builder) =>
        builder.WithHttpTransport(options => options.SessionMode = HttpServerSessionMode.Stateless);
}
