using ErpMcp.Domain;
using ErpMcp.Security;
using ErpMcp.Server.Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;
using AuthOptions = ErpMcp.Server.Configuration.AuthenticationOptions;

namespace ErpMcp.Server.Startup;

public static class AuthenticationRegistration
{
    /// <summary>Authorization policy requiring a caller that resolves to a real ERP user.</summary>
    public const string AuthenticatedErpUserPolicy = "ErpAuthenticatedUser";

    /// <summary>
    /// Registers API-key authentication and, when configured, JWT bearer alongside it. A request
    /// carrying an <c>Authorization: Bearer</c> header is routed to JWT; anything else is routed
    /// to the API-key scheme.
    /// </summary>
    public static IServiceCollection AddErpAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<AuthOptions>()
            .Bind(configuration.GetSection(AuthOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        var options = configuration.GetSection(AuthOptions.SectionName).Get<AuthOptions>() ?? new AuthOptions();

        services.AddHttpContextAccessor();
        services.AddScoped<IApiKeyAuthenticator, ApiKeyAuthenticator>();
        services.AddScoped<IErpCallerAccessor, HttpErpCallerAccessor>();
        services.AddSingleton<IAccessPolicy, AccessPolicy>();

        const string selectorScheme = "ErpSchemeSelector";

        var authentication = services.AddAuthentication(selectorScheme);

        authentication.AddPolicyScheme(selectorScheme, selectorScheme, policy =>
        {
            policy.ForwardDefaultSelector = context =>
            {
                if (options.EnableJwtBearer)
                {
                    var authorization = context.Request.Headers.Authorization.ToString();
                    if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
                    {
                        return JwtBearerDefaults.AuthenticationScheme;
                    }
                }

                return ApiKeyAuthenticationDefaults.AuthenticationScheme;
            };
        });

        authentication.AddScheme<ApiKeyAuthenticationOptions, ApiKeyAuthenticationHandler>(
            ApiKeyAuthenticationDefaults.AuthenticationScheme,
            scheme => scheme.HeaderName = options.ApiKeyHeader);

        if (options.EnableJwtBearer)
        {
            if (string.IsNullOrWhiteSpace(options.JwtAuthority))
            {
                throw new InvalidOperationException(
                    $"{AuthOptions.SectionName}:JwtAuthority is required when EnableJwtBearer is true.");
            }

            authentication.AddJwtBearer(jwt =>
            {
                jwt.Authority = options.JwtAuthority;
                jwt.Audience = options.JwtAudience;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = !string.IsNullOrWhiteSpace(options.JwtAudience),
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    NameClaimType = "preferred_username",
                    RoleClaimType = "roles",
                };

                // A token proves who the caller is; this server still decides what they may do.
                // The username in the token is matched to a seeded ERP user so that the same
                // policy layer drives both authentication methods.
                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = async context =>
                    {
                        var username = context.Principal?.Identity?.Name;
                        if (string.IsNullOrWhiteSpace(username))
                        {
                            context.Fail("The token carries no username claim.");
                            return;
                        }

                        var authenticator = context.HttpContext.RequestServices.GetRequiredService<IApiKeyAuthenticator>();
                        var caller = await authenticator.ResolveByUsernameAsync(username, context.HttpContext.RequestAborted);

                        if (caller is null)
                        {
                            context.Fail("The token's user is not known to this server.");
                            return;
                        }

                        context.Principal = caller.ToPrincipal(JwtBearerDefaults.AuthenticationScheme, "jwt");
                    },
                };
            });
        }

        services.AddAuthorizationBuilder()
            .AddPolicy(AuthenticatedErpUserPolicy, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => context.User.ToErpCaller().IsAuthenticated))
            .SetDefaultPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build());

        return services;
    }
}
