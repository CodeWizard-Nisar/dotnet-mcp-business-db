using ErpMcp.Data;
using ErpMcp.Migrations.SqlServer;
using ErpMcp.Migrations.Sqlite;
using ErpMcp.Server.Configuration;
using Microsoft.EntityFrameworkCore;

namespace ErpMcp.Server.Startup;

public static class DatabaseRegistration
{
    /// <summary>Connection string used when SQLite is selected and none is configured.</summary>
    public const string DefaultSqliteConnectionString = "Data Source=erp.db";

    /// <summary>
    /// Registers <see cref="ErpDbContext"/> against SQLite (the default) or SQL Server, as
    /// <c>Erp:Database:Provider</c> selects. Each provider has its own migrations assembly,
    /// because migrations carry provider-specific column types.
    /// </summary>
    public static IServiceCollection AddErpDatabase(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var options = configuration.GetSection(DatabaseOptions.SectionName).Get<DatabaseOptions>() ?? new DatabaseOptions();

        services.AddDbContext<ErpDbContext>(builder => Configure(builder, options));

        return services;
    }

    /// <summary>Applies the provider selection to a <see cref="DbContextOptionsBuilder"/>.</summary>
    public static void Configure(DbContextOptionsBuilder builder, DatabaseOptions options)
    {
        switch (options.Provider)
        {
            case DatabaseProvider.SqlServer:
                if (string.IsNullOrWhiteSpace(options.ConnectionString))
                {
                    throw new InvalidOperationException(
                        $"{DatabaseOptions.SectionName}:ConnectionString is required when Provider is SqlServer.");
                }

                builder.UseSqlServer(options.ConnectionString, sql =>
                {
                    sql.EnableRetryOnFailure();
                    sql.MigrationsAssembly(typeof(SqlServerDesignTimeDbContextFactory).Assembly.FullName);
                });
                break;

            case DatabaseProvider.Sqlite:
            default:
                var connectionString = string.IsNullOrWhiteSpace(options.ConnectionString)
                    ? DefaultSqliteConnectionString
                    : options.ConnectionString;

                builder.UseSqlite(connectionString, sqlite =>
                    sqlite.MigrationsAssembly(typeof(SqliteDesignTimeDbContextFactory).Assembly.FullName));
                break;
        }
    }
}
