using ErpMcp.Data;
using ErpMcp.Server.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ErpMcp.Server.Startup;

/// <summary>
/// Migrates and seeds the database at startup, then prints the generated demo API keys once —
/// they are not recoverable afterwards, because only their hashes are stored.
/// </summary>
public static class SeedRunner
{
    public static async Task RunAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<DatabaseOptions>>().Value;
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("ErpMcp.Seed");
        var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();

        if (options.MigrateOnStartup)
        {
            await db.Database.MigrateAsync(cancellationToken);
        }

        if (!options.SeedOnStartup)
        {
            return;
        }

        var result = await SeedData.EnsureSeededAsync(db, applyMigrations: false, cancellationToken);
        if (result.Users.Count == 0)
        {
            logger.LogInformation("Database already seeded; demo API keys were printed on first run.");
            return;
        }

        var lines = new List<string>
        {
            "",
            "=================================================================",
            " ErpMcp demo API keys - shown once, only hashes are stored.",
            " Pass one as the X-Api-Key header, or set Erp:Authentication:StdioUsername for stdio.",
            "=================================================================",
        };

        foreach (var user in result.Users)
        {
            lines.Add($" {user.Username,-12} {string.Join(", ", user.Roles),-18} {user.ApiKey}");
        }

        lines.Add("=================================================================");
        lines.Add("");

        // Written as one block so it cannot be interleaved with other log lines.
        logger.LogWarning("{DemoApiKeys}", string.Join(Environment.NewLine, lines));
    }
}
