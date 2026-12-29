using ErpMcp.Data;
using ErpMcp.Server.Startup;
using Microsoft.EntityFrameworkCore;
using Serilog;

// Two transports, one server. Over stdio the client launches this process and talks to it on
// standard input and output; over HTTP it is a web service. The tools, the policy layer and the
// audit log are identical either way.
if (StdioEntryPoint.IsRequested(args))
{
    return await StdioEntryPoint.RunAsync(args);
}

// Docker's HEALTHCHECK runs this against the server already listening in the container.
if (HealthCheckClient.IsRequested(args))
{
    return await HealthCheckClient.RunAsync();
}

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) => configuration
    .ReadFrom.Configuration(context.Configuration)
    .ReadFrom.Services(services)
    .Enrich.FromLogContext());

builder.Services.AddErpDatabase(builder.Configuration);
builder.Services.AddErpAuthentication(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<ErpDbContext>("database");

builder.Services
    .AddErpMcpServer(builder.Configuration)
    .WithErpHttpTransport();

var app = builder.Build();

app.UseSerilogRequestLogging();

await SeedRunner.RunAsync(app.Services);

app.UseAuthentication();
app.UseAuthorization();

// The MCP endpoint. Every request must authenticate; the policy layer then decides which tools
// the caller can see and what each one returns.
app.MapMcp().RequireAuthorization(AuthenticationRegistration.AuthenticatedErpUserPolicy);

app.MapHealthChecks("/health").AllowAnonymous();

app.MapGet("/", () => Results.Ok(new
{
    name = "ErpMcp",
    description = "MCP server over a small business database with per-user access control.",
    mcpEndpoint = "/",
    transport = "Streamable HTTP",
    health = "/health",
})).AllowAnonymous();

await app.RunAsync();
return 0;

/// <summary>Exposed so <c>WebApplicationFactory&lt;Program&gt;</c> can boot the server in tests.</summary>
public partial class Program;
