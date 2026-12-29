namespace ErpMcp.Server.Tools;

/// <summary>
/// Shared limits for every read tool. Results are always capped and always report whether they
/// were truncated, so a model never silently reasons over a partial answer.
/// </summary>
public static class ToolDefaults
{
    public const int DefaultLimit = 25;
    public const int MaxLimit = 200;

    /// <summary>Clamps a caller-supplied limit into the allowed range.</summary>
    public static int Clamp(int? limit) => limit is null or < 1 ? DefaultLimit : Math.Min(limit.Value, MaxLimit);
}
