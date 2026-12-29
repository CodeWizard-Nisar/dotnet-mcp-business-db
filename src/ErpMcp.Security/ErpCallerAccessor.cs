using ErpMcp.Domain;
using Microsoft.AspNetCore.Http;

namespace ErpMcp.Security;

/// <summary>
/// Gives tools the caller behind the current request without caring which transport carried it.
/// Over HTTP the caller comes from the authenticated principal; over stdio it is fixed for the
/// life of the process, because stdio has no per-request place to put a key.
/// </summary>
public interface IErpCallerAccessor
{
    ErpCaller Caller { get; }
}

/// <summary>Reads the caller from the current HTTP request's authenticated principal.</summary>
public sealed class HttpErpCallerAccessor(IHttpContextAccessor httpContextAccessor) : IErpCallerAccessor
{
    public ErpCaller Caller => httpContextAccessor.HttpContext?.User.ToErpCaller() ?? ErpCaller.Anonymous;
}

/// <summary>Returns one caller for every request. Used by the stdio transport.</summary>
public sealed class FixedErpCallerAccessor(ErpCaller caller) : IErpCallerAccessor
{
    public ErpCaller Caller { get; } = caller;
}
