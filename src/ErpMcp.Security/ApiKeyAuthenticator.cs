using ErpMcp.Data;
using ErpMcp.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ErpMcp.Security;

/// <summary>Resolves a caller from a demo API key or a username.</summary>
public interface IApiKeyAuthenticator
{
    /// <summary>
    /// Returns the caller the key belongs to, or <see langword="null"/> when the key is unknown,
    /// malformed, or belongs to a deactivated user.
    /// </summary>
    Task<ErpCaller?> AuthenticateAsync(string? apiKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the caller for a username, without a key. Used by the stdio transport, where the
    /// identity is fixed by configuration because there is no request to carry a header.
    /// </summary>
    Task<ErpCaller?> ResolveByUsernameAsync(string username, CancellationToken cancellationToken = default);
}

public sealed class ApiKeyAuthenticator(ErpDbContext db, ILogger<ApiKeyAuthenticator> logger) : IApiKeyAuthenticator
{
    public async Task<ErpCaller?> AuthenticateAsync(string? apiKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || !apiKey.StartsWith(ApiKey.Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        // The clear-text prefix narrows the search to one row; the hash is still verified in full,
        // so a guessed prefix on its own gets nobody in.
        var lookupPrefix = ApiKey.LookupPrefixOf(apiKey);

        var candidates = await LoadUsers(db)
            .Where(u => u.ApiKeyPrefix == lookupPrefix)
            .ToListAsync(cancellationToken);

        foreach (var user in candidates)
        {
            if (!ApiKey.Verify(apiKey, user.ApiKeyHash, user.ApiKeySalt))
            {
                continue;
            }

            if (!user.IsActive)
            {
                logger.LogWarning("Rejected a valid API key for deactivated user {Username}.", user.Username);
                return null;
            }

            return ToCaller(user);
        }

        return null;
    }

    public async Task<ErpCaller?> ResolveByUsernameAsync(string username, CancellationToken cancellationToken = default)
    {
        var user = await LoadUsers(db).SingleOrDefaultAsync(u => u.Username == username, cancellationToken);

        if (user is null)
        {
            logger.LogError("No user named {Username} exists; the caller cannot be resolved.", username);
            return null;
        }

        if (!user.IsActive)
        {
            logger.LogError("User {Username} is deactivated.", username);
            return null;
        }

        return ToCaller(user);
    }

    private static IQueryable<AppUser> LoadUsers(ErpDbContext db) =>
        db.Users.AsNoTracking().Include(u => u.Roles).Include(u => u.WarehouseScopes);

    private static ErpCaller ToCaller(AppUser user) => new(
        user.Id,
        user.Username,
        user.DisplayName,
        user.Roles.Select(r => r.Role).ToHashSet(),
        user.WarehouseScopes.Select(s => s.WarehouseId).ToList());
}
