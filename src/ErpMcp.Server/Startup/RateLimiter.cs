using ErpMcp.Domain;
using ErpMcp.Server.Configuration;
using ErpMcp.Security;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Startup;

/// <summary>The verdict for one attempted call.</summary>
/// <param name="Allowed">False when the caller has used up the window's permits.</param>
/// <param name="Remaining">Permits left in the current window.</param>
/// <param name="RetryAfterSeconds">Seconds until the window resets.</param>
public readonly record struct RateLimitDecision(bool Allowed, int Remaining, int RetryAfterSeconds);

/// <summary>
/// A fixed-window call counter, one window per caller.
/// <para>
/// Keyed on the user the API key resolved to rather than on the key itself, so rotating a key
/// cannot be used to buy a fresh allowance, and the same limit applies over stdio where there is
/// no key at all.
/// </para>
/// <para>
/// In memory, so each instance counts only its own traffic. That is the honest limit of this
/// implementation: behind several instances this throttles roughly, not exactly. A deployment
/// that needs a hard global cap should back this with a shared store, which is why callers depend
/// on the interface rather than this class.
/// </para>
/// </summary>
public interface IErpRateLimiter
{
    RateLimitDecision Check(ErpCaller caller);
}

public sealed class FixedWindowRateLimiter(IOptions<RateLimitOptions> options, TimeProvider? timeProvider = null)
    : IErpRateLimiter
{
    private readonly RateLimitOptions _options = options.Value;
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<string, Window> _windows = [];
    private readonly Lock _gate = new();

    private sealed record Window(DateTimeOffset StartedAt, int Used)
    {
        public int Used { get; set; } = Used;
    }

    public RateLimitDecision Check(ErpCaller caller)
    {
        if (!_options.Enabled || _options.PermitsPerWindow <= 0)
        {
            return new RateLimitDecision(true, int.MaxValue, 0);
        }

        var now = _time.GetUtcNow();
        var length = TimeSpan.FromSeconds(Math.Max(1, _options.WindowSeconds));
        var key = caller.IsAuthenticated ? caller.UserId.ToString() : $"anon:{caller.Username}";

        lock (_gate)
        {
            if (!_windows.TryGetValue(key, out var window) || now - window.StartedAt >= length)
            {
                window = new Window(now, 0);
                _windows[key] = window;
            }

            var resetsIn = (int)Math.Ceiling((window.StartedAt + length - now).TotalSeconds);

            if (window.Used >= _options.PermitsPerWindow)
            {
                return new RateLimitDecision(false, 0, Math.Max(1, resetsIn));
            }

            window.Used++;
            return new RateLimitDecision(true, _options.PermitsPerWindow - window.Used, Math.Max(0, resetsIn));
        }
    }
}

/// <summary>
/// Refuses a call once the caller has spent their window, before any permission check or database
/// work. A flood of calls a caller is not even allowed to make is still a flood, so this runs
/// first and throttles denials too.
/// </summary>
public static class RateLimitFilter
{
    internal static McpRequestFilter<CallToolRequestParams, CallToolResult> Filter =>
        next => async (context, cancellationToken) =>
        {
            var services = context.Services!;
            var caller = services.GetRequiredService<IErpCallerAccessor>().Caller;
            var decision = services.GetRequiredService<IErpRateLimiter>().Check(caller);

            if (decision.Allowed)
            {
                return await next(context, cancellationToken);
            }

            var toolName = context.Params?.Name ?? "unknown";
            var detail =
                $"Rate limit reached: too many tool calls. Try again in {decision.RetryAfterSeconds} second" +
                $"{(decision.RetryAfterSeconds == 1 ? "" : "s")}.";

            await services.GetRequiredService<IAuditLogWriter>().WriteAsync(
                new AuditRecord(caller, toolName, context.Params?.Arguments, AuditStatus.RateLimited, 0, detail),
                cancellationToken);

            return new CallToolResult
            {
                Content = [new TextContentBlock { Text = detail }],
                IsError = true,
            };
        };
}
