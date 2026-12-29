using ErpMcp.Data;
using ErpMcp.Server.Startup;
using Microsoft.EntityFrameworkCore;
using Serilog;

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

/// <summary>Exposed so <c>WebApplicationFactory&lt;Program&gt;</c> can boot the server in tests.</summary>
public partial class Program;
