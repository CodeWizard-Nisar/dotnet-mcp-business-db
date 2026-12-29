using System.ComponentModel.DataAnnotations;
using ErpMcp.Domain;
using Microsoft.AspNetCore.Authorization;

namespace ErpMcp.Server.Admin;

/// <summary>Settings for the admin API and the dashboard that calls it.</summary>
public sealed class AdminApiOptions
{
    public const string SectionName = "Erp:AdminApi";

    /// <summary>Turns the admin API off entirely, for a deployment that only wants MCP.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Browser origins allowed to call the admin API. Defaults to the Vite dev server. A browser
    /// sends the API key from script, so this list is what stops any other site's page from using
    /// a signed-in developer's key.
    /// </summary>
    [MinLength(0)]
    public string[] AllowedOrigins { get; set; } =
        ["http://localhost:5173", "http://127.0.0.1:5173"];
}

public static class AdminApiRegistration
{
    public const string AdminOnlyPolicy = "ErpAdminApi";
    public const string DashboardCorsPolicy = "ErpDashboard";

    public static IServiceCollection AddErpAdminApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AdminApiOptions>()
            .Bind(configuration.GetSection(AdminApiOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var options = configuration.GetSection(AdminApiOptions.SectionName).Get<AdminApiOptions>() ?? new AdminApiOptions();

        services.AddScoped<PermissionMatrixBuilder>();

        services.AddAuthorizationBuilder()
            .AddPolicy(AdminOnlyPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(nameof(ErpRole.Admin)));

        services.AddCors(cors => cors.AddPolicy(DashboardCorsPolicy, builder =>
        {
            // Named origins only. AllowAnyOrigin plus a credential header is exactly the
            // combination that lets any page a developer visits call this API with their key.
            builder
                .WithOrigins(options.AllowedOrigins)
                .WithHeaders("X-Api-Key", "Content-Type")
                .WithMethods("GET", "POST")
                .SetPreflightMaxAge(TimeSpan.FromHours(1));
        }));

        return services;
    }
}
