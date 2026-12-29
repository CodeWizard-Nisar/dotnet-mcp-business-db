using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ErpMcp.Security;

public sealed class ApiKeyAuthenticationOptions : AuthenticationSchemeOptions
{
    /// <summary>The request header carrying the key. Defaults to <c>X-Api-Key</c>.</summary>
    public string HeaderName { get; set; } = ApiKeyAuthenticationDefaults.DefaultHeaderName;
}

public static class ApiKeyAuthenticationDefaults
{
    public const string AuthenticationScheme = "ErpApiKey";
    public const string DefaultHeaderName = "X-Api-Key";
    public const string AuthenticationMethod = "api-key";
}

/// <summary>
/// Authenticates a request from the demo API key header. The key is verified against a stored
/// PBKDF2 hash; on success the request carries a principal with the user's roles and warehouse
/// scope, which the MCP policy filters then read.
/// </summary>
public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<ApiKeyAuthenticationOptions> options,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IApiKeyAuthenticator authenticator)
    : AuthenticationHandler<ApiKeyAuthenticationOptions>(options, loggerFactory, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var headerName = Options.HeaderName;

        if (!Request.Headers.TryGetValue(headerName, out var values))
        {
            // No key at all is "no result", not a failure: another scheme may still authenticate.
            return AuthenticateResult.NoResult();
        }

        var apiKey = values.ToString();
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return AuthenticateResult.Fail($"The {headerName} header was empty.");
        }

        var caller = await authenticator.AuthenticateAsync(apiKey, Context.RequestAborted);
        if (caller is null)
        {
            // Deliberately vague: never say whether the key was unknown, malformed or deactivated.
            Logger.LogWarning("Rejected a request with an invalid {HeaderName} header.", headerName);
            return AuthenticateResult.Fail("The API key is not valid.");
        }

        var principal = caller.ToPrincipal(
            ApiKeyAuthenticationDefaults.AuthenticationScheme,
            ApiKeyAuthenticationDefaults.AuthenticationMethod);

        return AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.Headers.WWWAuthenticate = $"{Scheme.Name} header=\"{Options.HeaderName}\"";
        return base.HandleChallengeAsync(properties);
    }
}
