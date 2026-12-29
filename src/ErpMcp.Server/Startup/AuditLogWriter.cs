using System.Text.Json;
using System.Text.Json.Nodes;
using ErpMcp.Data;
using ErpMcp.Domain;
using Microsoft.EntityFrameworkCore;

namespace ErpMcp.Server.Startup;

/// <summary>Records every tool call: who called what, with which arguments, and how it ended.</summary>
public interface IAuditLogWriter
{
    Task WriteAsync(AuditRecord record, CancellationToken cancellationToken = default);
}

/// <param name="Caller">The authenticated caller, or <see cref="ErpCaller.Anonymous"/>.</param>
/// <param name="ToolName">The tool as the client named it.</param>
/// <param name="Arguments">Raw arguments; redacted before they are stored.</param>
/// <param name="Status">How the call ended.</param>
/// <param name="DurationMs">Wall-clock duration of the call.</param>
/// <param name="Detail">Why a call was denied or failed. Never a stack trace.</param>
public sealed record AuditRecord(
    ErpCaller Caller,
    string ToolName,
    IDictionary<string, JsonElement>? Arguments,
    AuditStatus Status,
    int DurationMs,
    string? Detail = null);

/// <summary>
/// Writes audit entries on a scope of their own.
/// <para>
/// A tool's own <see cref="ErpDbContext"/> may be mid-transaction or holding a failed change when
/// the call ends, so reusing it would lose exactly the entries that matter most — the failures.
/// This takes a fresh scope every time, which also means an audit write cannot roll back a tool's
/// own work.
/// </para>
/// </summary>
public sealed class AuditLogWriter(IServiceScopeFactory scopeFactory, ILogger<AuditLogWriter> logger) : IAuditLogWriter
{
    /// <summary>
    /// Argument names whose values never reach the audit log. Matched case-insensitively as a
    /// substring, so <c>apiKey</c>, <c>api_key</c> and <c>newApiKeySecret</c> are all caught.
    /// </summary>
    private static readonly string[] SensitiveFragments =
        ["password", "secret", "token", "apikey", "api_key", "credential", "authorization", "salt", "hash"];

    /// <summary>Matches the column length in <see cref="ErpDbContext"/>, leaving room for the marker.</summary>
    private const int MaxArgumentsLength = 4000;

    public async Task WriteAsync(AuditRecord record, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ErpDbContext>();

            db.AuditLog.Add(new AuditLogEntry
            {
                OccurredAt = DateTime.UtcNow,
                UserId = record.Caller.IsAuthenticated ? record.Caller.UserId : null,
                Username = Truncate(record.Caller.Username, 64),
                ToolName = Truncate(record.ToolName, 64),
                ArgumentsRedacted = Redact(record.Arguments),
                Status = record.Status,
                DurationMs = record.DurationMs,
                Detail = record.Detail is null ? null : Truncate(record.Detail, 1000),
            });

            await db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            // An audit write that fails must not turn a successful read into an error for the
            // caller, but it must be loud: a silently missing audit trail is worse than a noisy one.
            logger.LogError(
                ex,
                "Failed to write the audit entry for {ToolName} called by {Username}.",
                record.ToolName,
                record.Caller.Username);
        }
    }

    /// <summary>
    /// Serialises arguments with sensitive values replaced by <c>"***"</c>. The argument names are
    /// kept, because knowing which filter a user applied is the point of the log; only values go.
    /// </summary>
    internal static string Redact(IDictionary<string, JsonElement>? arguments)
    {
        if (arguments is null || arguments.Count == 0)
        {
            return "{}";
        }

        var redacted = new JsonObject();

        foreach (var (name, value) in arguments)
        {
            redacted[name] = IsSensitive(name)
                ? JsonValue.Create("***")
                : JsonNode.Parse(value.GetRawText());
        }

        var json = redacted.ToJsonString();

        return json.Length <= MaxArgumentsLength
            ? json
            : string.Concat(json.AsSpan(0, MaxArgumentsLength - 14), "\"...truncated\"");
    }

    private static bool IsSensitive(string name) =>
        SensitiveFragments.Any(fragment => name.Contains(fragment, StringComparison.OrdinalIgnoreCase));

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
