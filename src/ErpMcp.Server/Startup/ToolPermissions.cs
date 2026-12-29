using ErpMcp.Domain;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Startup;

/// <summary>
/// Maps each registered tool to the permission it declares with <see cref="RequiresPermissionAttribute"/>.
/// <para>
/// Built from the SDK's own registered <see cref="McpServerTool"/> instances rather than from a
/// hand-written list, so a tool cannot be added without this layer seeing it. One declaration on
/// the method therefore drives both <c>tools/list</c> filtering and the <c>tools/call</c> check,
/// and the two can never disagree about what a tool requires.
/// </para>
/// </summary>
public sealed class ToolPermissions
{
    private readonly Dictionary<string, Permission> _required;

    public ToolPermissions(IEnumerable<McpServerTool> tools)
    {
        _required = [];
        var undeclared = new List<string>();

        foreach (var tool in tools)
        {
            var name = tool.ProtocolTool.Name;
            var declared = tool.Metadata.OfType<RequiresPermissionAttribute>().FirstOrDefault();

            if (declared is null)
            {
                undeclared.Add(name);
                continue;
            }

            _required[name] = declared.Permission;
        }

        UndeclaredTools = undeclared;
    }

    /// <summary>
    /// Registered tools carrying no <see cref="RequiresPermissionAttribute"/>. Such a tool is
    /// refused at call time rather than quietly exposed, and a test asserts this list is empty so
    /// the mistake surfaces in CI rather than in front of a user.
    /// </summary>
    public IReadOnlyList<string> UndeclaredTools { get; }

    /// <summary>Every tool name this server knows about, with the permission it needs.</summary>
    public IReadOnlyDictionary<string, Permission> All => _required;

    /// <summary>
    /// The permission <paramref name="toolName"/> needs, or null when the tool declares none.
    /// A null result means "refuse": see <see cref="UndeclaredTools"/>.
    /// </summary>
    public Permission? Required(string toolName) =>
        _required.TryGetValue(toolName, out var permission) ? permission : null;

    /// <summary>Whether the caller may call <paramref name="toolName"/> at all.</summary>
    public bool IsVisibleTo(string toolName, ErpCaller caller, IAccessPolicy policy) =>
        Required(toolName) is { } permission && policy.IsAllowed(caller, permission);
}
