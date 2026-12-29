using ErpMcp.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace ErpMcp.Tests.Infrastructure;

/// <summary>
/// Boots the real server in memory for integration tests, with the configured database replaced by
/// a private in-memory SQLite one. Everything else — authentication, the policy layer, the MCP
/// endpoint — is exactly what runs in production.
/// </summary>
public sealed class ErpServerFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new($"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared");

    /// <summary>The demo users and their one-time API keys, available once the host has started.</summary>
    public SeedResult Seed { get; private set; } = SeedResult.Empty;

    /// <summary>The API key seeded for <paramref name="username"/>.</summary>
    public string ApiKeyFor(string username) =>
        Seed.Users.Single(u => u.Username == username).ApiKey;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(Environments.Development);

        builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                // The factory seeds the database itself, after swapping the provider below.
                ["Erp:Database:MigrateOnStartup"] = "false",
                ["Erp:Database:SeedOnStartup"] = "false",
            }));

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<ErpDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.RemoveAll<ErpDbContext>();

            _connection.Open();
            services.AddDbContext<ErpDbContext>(options => options.UseSqlite(_connection));
        });
    }

    /// <summary>Starts the host and seeds its database. Call once per test class.</summary>
    public async Task InitializeAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();
        await db.Database.EnsureCreatedAsync();
        Seed = await SeedData.SeedAsync(db);
    }

    /// <summary>An <see cref="HttpClient"/> that authenticates as <paramref name="username"/>.</summary>
    public HttpClient CreateClientFor(string username)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", ApiKeyFor(username));
        return client;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
        }
    }
}
