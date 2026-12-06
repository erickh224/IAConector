using IAConector.Domain.Tools;

namespace IAConector.Application.Options;

/// <summary>
/// Reglas de allow/ask/deny por tool, evaluadas en orden (la primera regla que matchea gana).
/// Sin match, se usa <see cref="Default"/>. Pensado sobre todo para tools de MCP local
/// (<c>mcp__&lt;server&gt;__&lt;tool&gt;</c>), pero aplica a cualquier nombre de tool.
/// </summary>
public sealed class ToolPolicyOptions {
    public const string SectionName = "ToolPolicy";

    public string Default { get; set; } = ToolPolicyAction.Ask;

    public List<ToolPolicyRuleOptions> Rules { get; set; } = [];
}

public sealed class ToolPolicyRuleOptions {
    /// <summary>Patrón glob simple (sólo <c>*</c> como comodín), ej. <c>mcp__filesystem__read*</c>.</summary>
    public string Match { get; set; } = string.Empty;

    public string Action { get; set; } = ToolPolicyAction.Ask;
}
