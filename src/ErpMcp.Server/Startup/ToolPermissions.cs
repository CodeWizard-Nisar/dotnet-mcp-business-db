using ErpMcp.Domain;
using ModelContextProtocol.Server;

namespace ErpMcp.Server.Startup;

/// <summary>What one tool declares about itself.</summary>
/// <param name="Name">The tool name as clients see it.</param>
/// <param name="Title">The human-readable title, where the tool gives one.</param>
/// <param name="Description">The description shown to a model.</param>
/// <param name="Required">The permission the tool needs, or null when it declares none.</param>
/// <param name="IsWrite">True when the tool changes data and therefore needs <c>confirm</c>.</param>
/// <param name="MaskedFields">Fields withheld unless the caller holds the paired permission.</param>
/// <param name="RowScopes">The row-level limits that can narrow this tool's results.</param>
public sealed record ToolDescriptor(
    string Name,
    string? Title,
    string? Description,
    Permission? Required,
    bool IsWrite,
    IReadOnlyList<(Permission Permission, string Field)> MaskedFields,
    IReadOnlyList<RowScopeKind> RowScopes);

/// <summary>
/// Everything the server knows about its own tools, read from the SDK's registered
/// <see cref="McpServerTool"/> instances rather than from a list written by hand.
/// <para>
/// One set of attributes on the method therefore drives <c>tools/list</c> filtering, the
/// <c>tools/call</c> check, the write guard and the permission matrix the dashboard shows. None
/// of them can disagree with the others, because none of them has its own copy of the rules.
/// </para>
/// </summary>
public sealed class ToolPermissions
{
    private readonly Dictionary<string, ToolDescriptor> _tools;

    public ToolPermissions(IEnumerable<McpServerTool> tools)
    {
        _tools = [];
        var undeclared = new List<string>();

        foreach (var tool in tools)
        {
            var name = tool.ProtocolTool.Name;
            var required = tool.Metadata.OfType<RequiresPermissionAttribute>().FirstOrDefault()?.Permission;

            if (required is null)
            {
                undeclared.Add(name);
            }

            _tools[name] = new ToolDescriptor(
                Name: name,
                Title: tool.ProtocolTool.Title,
                Description: tool.ProtocolTool.Description,
                Required: required,
                IsWrite: tool.Metadata.OfType<WriteToolAttribute>().Any(),
                MaskedFields: [.. tool.Metadata.OfType<MaskedFieldAttribute>()
                    .Select(m => (m.Permission, m.Field))
                    .Distinct()],
                RowScopes: [.. tool.Metadata.OfType<RowScopedAttribute>()
                    .Select(r => r.Kind)
                    .Distinct()]);
        }

        UndeclaredTools = undeclared;
    }

    /// <summary>
    /// Registered tools carrying no <see cref="RequiresPermissionAttribute"/>. Such a tool is
    /// refused at call time rather than quietly exposed, and a test asserts this list is empty so
    /// the mistake surfaces in CI rather than in front of a user.
    /// </summary>
    public IReadOnlyList<string> UndeclaredTools { get; }

    /// <summary>Every tool this server knows about, by name.</summary>
    public IReadOnlyDictionary<string, ToolDescriptor> All => _tools;

    /// <summary>The permission <paramref name="toolName"/> needs, or null when it declares none.</summary>
    public Permission? Required(string toolName) =>
        _tools.TryGetValue(toolName, out var tool) ? tool.Required : null;

    /// <summary>Whether the caller may call <paramref name="toolName"/> at all.</summary>
    public bool IsVisibleTo(string toolName, ErpCaller caller, IAccessPolicy policy) =>
        Required(toolName) is { } permission && policy.IsAllowed(caller, permission);
}
