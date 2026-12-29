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
builder.Services.AddHealthChecks().AddDbContextCheck<ErpDbContext>("database");

var app = builder.Build();

app.UseSerilogRequestLogging();

await SeedRunner.RunAsync(app.Services);

app.MapHealthChecks("/health");

app.MapGet("/", () => Results.Ok(new
{
    name = "ErpMcp",
    description = "MCP server over a small business database with per-user access control.",
    health = "/health",
}));

await app.RunAsync();

/// <summary>Exposed so <c>WebApplicationFactory&lt;Program&gt;</c> can boot the server in tests.</summary>
public partial class Program;
