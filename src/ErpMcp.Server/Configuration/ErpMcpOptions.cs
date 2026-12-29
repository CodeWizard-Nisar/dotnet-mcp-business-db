using System.ComponentModel.DataAnnotations;

namespace ErpMcp.Server.Configuration;

/// <summary>Which database the server talks to.</summary>
public sealed class DatabaseOptions
{
    public const string SectionName = "Erp:Database";

    /// <summary><c>Sqlite</c> (default, zero setup) or <c>SqlServer</c>.</summary>
    public DatabaseProvider Provider { get; set; } = DatabaseProvider.Sqlite;

    /// <summary>Connection string. Falls back to a local SQLite file when empty.</summary>
    public string ConnectionString { get; set; } = "";

    /// <summary>Apply EF Core migrations on startup. Turn off for a managed deployment.</summary>
    public bool MigrateOnStartup { get; set; } = true;

    /// <summary>Seed fake demo data when the database holds no users.</summary>
    public bool SeedOnStartup { get; set; } = true;
}

public enum DatabaseProvider
{
    Sqlite = 0,
    SqlServer = 1,
}

/// <summary>How a caller proves who they are.</summary>
public sealed class AuthenticationOptions
{
    public const string SectionName = "Erp:Authentication";

    /// <summary>HTTP header carrying the demo API key.</summary>
    [Required]
    public string ApiKeyHeader { get; set; } = "X-Api-Key";

    /// <summary>Accept JWT bearer tokens in addition to API keys.</summary>
    public bool EnableJwtBearer { get; set; }

    /// <summary>OIDC authority for JWT validation. Required when <see cref="EnableJwtBearer"/> is true.</summary>
    public string? JwtAuthority { get; set; }

    /// <summary>Expected JWT audience.</summary>
    public string? JwtAudience { get; set; }

    /// <summary>
    /// Username the stdio transport runs as. stdio has no HTTP request to carry a key, so the
    /// identity is fixed per process — one Claude Desktop entry per demo user.
    /// </summary>
    public string? StdioUsername { get; set; }
}

/// <summary>Per-API-key request budget.</summary>
public sealed class RateLimitOptions
{
    public const string SectionName = "Erp:RateLimit";

    public bool Enabled { get; set; } = true;

    /// <summary>Maximum tool calls per <see cref="WindowSeconds"/> for one API key.</summary>
    [Range(1, 100_000)]
    public int PermitsPerWindow { get; set; } = 60;

    [Range(1, 3600)]
    public int WindowSeconds { get; set; } = 60;
}
