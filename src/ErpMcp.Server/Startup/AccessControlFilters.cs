using System.Diagnostics;
using ErpMcp.Domain;
using ErpMcp.Security;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Startup;

/// <summary>
/// The access-control layer, applied as SDK request filters so it wraps every tool without a
/// single tool having to remember to call it.
/// <para>
/// These filters live in the base <c>ModelContextProtocol</c> package rather than the ASP.NET one,
/// so the same rules apply over stdio, where there is no <c>HttpContext</c> and no ASP.NET
/// authorization pipeline to lean on.
/// </para>
/// </summary>
public static class AccessControlFilters
{
    public static IMcpServerBuilder WithErpAccessControl(this IMcpServerBuilder builder) =>
        builder.WithRequestFilters(filters =>
        {
            filters.AddListToolsFilter(FilterToolList);
            filters.AddReadResourceFilter(MarkResourceReadPrivate);

            // Registration order is execution order, outermost first:
            //   rate limit -> permission check and audit -> write guard -> the tool.
            // The limit is spent before any permission work, so a flood of calls a caller is not
            // allowed to make is throttled too. The audit filter sits outside the write guard, so
            // its entry is written after that transaction has ended and survives a rolled-back
            // preview.
            filters.AddCallToolFilter(RateLimitFilter.Filter);
            filters.AddCallToolFilter(CheckPermissionAndAudit);
            filters.AddCallToolFilter(WriteGuard.Filter);
        });

    /// <summary>
    /// Removes tools the caller's roles do not allow, so a model is never shown a tool it cannot
    /// use. Hiding the tool is the honest answer: offering one that always fails wastes a model's
    /// turn and teaches it nothing about what it may do instead.
    /// </summary>
    private static McpRequestFilter<ListToolsRequestParams, ListToolsResult> FilterToolList =>
        next => async (context, cancellationToken) =>
        {
            var result = await next(context, cancellationToken);

            var (caller, policy, permissions) = Resolve(context.Services);

            result.Tools = [.. result.Tools.Where(tool => permissions.IsVisibleTo(tool.Name, caller, policy))];

            // The list now varies per user. Without this a shared cache or gateway is entitled to
            // treat it as public and serve one caller's tools to another: an absent cacheScope
            // means public, so filtering alone would not be enough.
            result.CacheScope = CacheScope.Private;

            return result;
        };

    /// <summary>
    /// <c>erp://whoami</c> is different for every caller, so no shared cache may reuse one
    /// caller's copy for another.
    /// </summary>
    private static McpRequestFilter<ReadResourceRequestParams, ReadResourceResult> MarkResourceReadPrivate =>
        next => async (context, cancellationToken) =>
        {
            var result = await next(context, cancellationToken);
            result.CacheScope = CacheScope.Private;
            return result;
        };

    /// <summary>
    /// Enforces the permission a tool declares, then records the call. Runs for every tool, so a
    /// tool cannot be reached without both happening.
    /// </summary>
    private static McpRequestFilter<CallToolRequestParams, CallToolResult> CheckPermissionAndAudit =>
        next => async (context, cancellationToken) =>
        {
            var toolName = context.Params?.Name ?? "unknown";
            var arguments = context.Params?.Arguments;

            var (caller, policy, permissions) = Resolve(context.Services);
            var audit = context.Services!.GetRequiredService<IAuditLogWriter>();

            // Read the requirement from the tool that actually matched, so a rename or an alias
            // cannot be used to reach a tool under a name the map does not cover.
            var required = context.MatchedPrimitive?.Metadata.OfType<RequiresPermissionAttribute>()
                .FirstOrDefault()?.Permission ?? permissions.Required(toolName);

            if (required is null)
            {
                // Fail closed. A tool with no declared permission is a mistake in the server, not
                // an invitation; a test asserts this never happens, so this is the last line of defence.
                var detail = context.MatchedPrimitive is null
                    ? $"No tool named '{toolName}' exists."
                    : $"The tool '{toolName}' declares no required permission and was refused.";

                await audit.WriteAsync(
                    new AuditRecord(caller, toolName, arguments, AuditStatus.Denied, 0, detail),
                    cancellationToken);

                return Denied(detail);
            }

            if (!policy.IsAllowed(caller, required.Value))
            {
                var roles = caller.Roles.Count == 0
                    ? "none"
                    : string.Join(", ", caller.Roles.Select(r => r.ToString()).Order(StringComparer.Ordinal));

                var detail =
                    $"Access denied: '{toolName}' requires the {required.Value} permission, which your " +
                    $"roles ({roles}) do not grant.";

                await audit.WriteAsync(
                    new AuditRecord(caller, toolName, arguments, AuditStatus.Denied, 0, detail),
                    cancellationToken);

                return Denied($"{detail} Read the erp://whoami resource to see what you are allowed to do.");
            }

            var stopwatch = Stopwatch.StartNew();

            try
            {
                var result = await next(context, cancellationToken);
                stopwatch.Stop();

                // A write tool that was not confirmed changed nothing, so recording it as a
                // success would overstate what happened. WriteGuard flags it here.
                var previewOnly = context.Items.TryGetValue(WriteGuard.PreviewItemKey, out var flag) && flag is true;

                var status = result.IsError is true
                    ? AuditStatus.Error
                    : previewOnly ? AuditStatus.PreviewOnly : AuditStatus.Success;

                await audit.WriteAsync(
                    new AuditRecord(
                        caller,
                        toolName,
                        arguments,
                        status,
                        (int)stopwatch.ElapsedMilliseconds,
                        result.IsError is true ? FirstTextOf(result) : null),
                    cancellationToken);

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                // The exception message is recorded for an operator to read in the audit log; what
                // goes back to the caller is decided by the SDK, which returns a generic message
                // for anything that is not an McpException. No stack trace is stored either way.
                await audit.WriteAsync(
                    new AuditRecord(caller, toolName, arguments, AuditStatus.Error, (int)stopwatch.ElapsedMilliseconds, ex.Message),
                    cancellationToken);

                throw;
            }
        };

    private static CallToolResult Denied(string message) =>
        new() { Content = [new TextContentBlock { Text = message }], IsError = true };

    private static string? FirstTextOf(CallToolResult result) =>
        result.Content.OfType<TextContentBlock>().FirstOrDefault()?.Text;

    private static (ErpCaller Caller, IAccessPolicy Policy, ToolPermissions Permissions) Resolve(IServiceProvider? services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return (
            services.GetRequiredService<IErpCallerAccessor>().Caller,
            services.GetRequiredService<IAccessPolicy>(),
            services.GetRequiredService<ToolPermissions>());
    }
}
