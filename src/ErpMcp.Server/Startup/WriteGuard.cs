using System.Text.Json;
using ErpMcp.Data;
using ErpMcp.Domain;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Startup;

/// <summary>
/// Makes <c>confirm=true</c> a property of the server rather than a habit of each tool.
/// <para>
/// Every tool marked <see cref="WriteToolAttribute"/> runs inside a database transaction that is
/// committed only when the caller passed <c>confirm=true</c>, and rolled back otherwise. So a
/// write tool that forgot to check the flag still cannot change anything, and the preview it
/// returns is accurate because the work genuinely ran before being undone.
/// </para>
/// <para>
/// The audit entry is written by the outer filter, after this transaction has ended, so a preview
/// is recorded even though nothing it did survives.
/// </para>
/// </summary>
public static class WriteGuard
{
    /// <summary>The argument a write tool uses to say "apply this for real".</summary>
    public const string ConfirmArgument = "confirm";

    /// <summary>Set on the request so the audit filter can record the call as a preview.</summary>
    public const string PreviewItemKey = "erp.write.preview";

    internal static McpRequestFilter<CallToolRequestParams, CallToolResult> Filter =>
        next => async (context, cancellationToken) =>
        {
            var isWrite = context.MatchedPrimitive?.Metadata.OfType<WriteToolAttribute>().Any() is true;

            if (!isWrite)
            {
                return await next(context, cancellationToken);
            }

            var confirmed = ReadConfirm(context.Params?.Arguments);
            context.Items[PreviewItemKey] = !confirmed;

            var db = context.Services!.GetRequiredService<ErpDbContext>();

            // The transaction has to run inside the provider's execution strategy. On SQL Server
            // that strategy retries transient failures, and it refuses a transaction started
            // outside it, because it could not retry half an operation it does not own. Opening
            // one directly throws there — so the whole unit is handed to the strategy instead.
            // On SQLite the default strategy simply runs it once.
            var strategy = db.Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(async token =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(token);

                try
                {
                    var result = await next(context, token);

                    if (confirmed && result.IsError is not true)
                    {
                        await transaction.CommitAsync(token);
                    }
                    else
                    {
                        // Not confirmed, or the tool reported a failure: leave the database untouched.
                        await transaction.RollbackAsync(token);
                    }

                    return result;
                }
                catch
                {
                    await transaction.RollbackAsync(token);
                    throw;
                }
            }, cancellationToken);
        };

    /// <summary>
    /// Reads <c>confirm</c> from the raw arguments. Anything that is not the JSON literal
    /// <c>true</c> counts as "not confirmed", including the string <c>"true"</c>: a write is too
    /// consequential to infer from a loosely typed value.
    /// </summary>
    internal static bool ReadConfirm(IDictionary<string, JsonElement>? arguments) =>
        arguments is not null
        && arguments.TryGetValue(ConfirmArgument, out var value)
        && value.ValueKind is JsonValueKind.True;
}
