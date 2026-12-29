using ErpMcp.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ErpMcp.Migrations.SqlServer;

/// <summary>
/// Used only by <c>dotnet ef</c> when generating or scripting the SQL Server migrations. The
/// connection string here is never connected to while scaffolding a migration.
/// </summary>
public sealed class SqlServerDesignTimeDbContextFactory : IDesignTimeDbContextFactory<ErpDbContext>
{
    public ErpDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<ErpDbContext>()
            .UseSqlServer(
                "Server=localhost,1433;Database=ErpMcp;User Id=sa;Password=design-time-only;TrustServerCertificate=true",
                sql => sql.MigrationsAssembly(typeof(SqlServerDesignTimeDbContextFactory).Assembly.FullName))
            .Options;

        return new ErpDbContext(options);
    }
}
