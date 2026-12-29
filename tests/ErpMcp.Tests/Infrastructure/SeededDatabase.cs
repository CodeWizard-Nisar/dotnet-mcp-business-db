using ErpMcp.Data;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ErpMcp.Tests.Infrastructure;

/// <summary>
/// A throwaway SQLite database, migrated and seeded once per test class. Uses a shared in-memory
/// database kept alive by an open connection, so nothing is written to disk and each fixture is
/// isolated from every other.
/// </summary>
public sealed class SeededDatabase : IAsyncDisposable
{
    private readonly SqliteConnection _connection;

    private SeededDatabase(SqliteConnection connection, DbContextOptions<ErpDbContext> options, SeedResult seed)
    {
        _connection = connection;
        Options = options;
        Seed = seed;
    }

    public DbContextOptions<ErpDbContext> Options { get; }

    /// <summary>The demo users and their one-time API keys, as the seeder produced them.</summary>
    public SeedResult Seed { get; }

    public static async Task<SeededDatabase> CreateAsync()
    {
        var connection = new SqliteConnection($"Data Source={Guid.NewGuid():N};Mode=Memory;Cache=Shared");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<ErpDbContext>()
            .UseSqlite(connection)
            .Options;

        await using var db = new ErpDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var seed = await SeedData.SeedAsync(db);

        return new SeededDatabase(connection, options, seed);
    }

    /// <summary>Opens a fresh context over the same database.</summary>
    public ErpDbContext NewContext() => new(Options);

    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync();
    }
}
