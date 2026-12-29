using ErpMcp.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ErpMcp.Migrations.Sqlite;

/// <summary>
/// Used only by <c>dotnet ef</c> when generating or scripting the SQLite migrations. The running
/// server configures its own <see cref="ErpDbContext"/> from <c>appsettings.json</c>.
/// </summary>
public sealed class SqliteDesignTimeDbContextFactory : IDesignTimeDbContextFactory<ErpDbContext>
{
    public ErpDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>()
            .UseSqlite(
                "Data Source=erp-design.db",
                sqlite => sqlite.MigrationsAssembly(typeof(SqliteDesignTimeDbContextFactory).Assembly.FullName))
            .Options;

        return new ErpDbContext(options);
    }
}
