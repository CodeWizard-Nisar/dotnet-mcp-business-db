using System.Globalization;
using System.Security.Claims;
using ErpMcp.Domain;

namespace ErpMcp.Security;

/// <summary>
/// Translates between an <see cref="ErpCaller"/> and the <see cref="ClaimsPrincipal"/> that ASP.NET
/// Core authentication produces, so HTTP requests and stdio sessions describe the caller the same way.
/// </summary>
public static class ErpClaims
{
    public const string UserIdClaim = "erp:user_id";
    public const string WarehouseClaim = "erp:warehouse_id";
    public const string AuthenticationMethodClaim = "erp:auth_method";

    /// <summary>Builds the principal for an authenticated caller.</summary>
    public static ClaimsPrincipal ToPrincipal(this ErpCaller caller, string authenticationScheme, string authenticationMethod)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, caller.UserId.ToString(CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, caller.Username),
            new(UserIdClaim, caller.UserId.ToString(CultureInfo.InvariantCulture)),
            new(AuthenticationMethodClaim, authenticationMethod),
        };

        if (!string.IsNullOrEmpty(caller.DisplayName))
        {
            claims.Add(new Claim(ClaimTypes.GivenName, caller.DisplayName));
        }

        claims.AddRange(caller.Roles.Select(role => new Claim(ClaimTypes.Role, role.ToString())));
        claims.AddRange(caller.WarehouseIds.Select(id =>
            new Claim(WarehouseClaim, id.ToString(CultureInfo.InvariantCulture))));

        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationScheme, ClaimTypes.Name, ClaimTypes.Role));
    }

    /// <summary>
    /// Rebuilds the caller from a principal. Returns <see cref="ErpCaller.Anonymous"/> when the
    /// principal is missing, unauthenticated, or carries no usable ERP user id.
    /// </summary>
    public static ErpCaller ToErpCaller(this ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return ErpCaller.Anonymous;
        }

        var userIdValue = principal.FindFirstValue(UserIdClaim) ?? principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(userIdValue, CultureInfo.InvariantCulture, out var userId) || userId == 0)
        {
            return ErpCaller.Anonymous;
        }

        var roles = new HashSet<ErpRole>();
        foreach (var claim in principal.FindAll(ClaimTypes.Role))
        {
            if (Enum.TryParse<ErpRole>(claim.Value, ignoreCase: true, out var role))
            {
                roles.Add(role);
            }
        }

        var warehouseIds = principal.FindAll(WarehouseClaim)
            .Select(c => int.TryParse(c.Value, CultureInfo.InvariantCulture, out var id) ? id : 0)
            .Where(id => id != 0)
            .ToList();

        return new ErpCaller(
            userId,
            principal.FindFirstValue(ClaimTypes.Name) ?? "unknown",
            principal.FindFirstValue(ClaimTypes.GivenName) ?? principal.FindFirstValue(ClaimTypes.Name) ?? "unknown",
            roles,
            warehouseIds);
    }
}
