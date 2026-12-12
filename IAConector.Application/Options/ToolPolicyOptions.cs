using IAConector.Domain.Tools;

namespace IAConector.Application.Options;

public sealed class ToolPolicyOptions {
    public const string SectionName = "ToolPolicy";

    public string Default { get; set; } = ToolPolicyAction.Ask;

    public List<ToolPolicyRuleOptions> Rules { get; set; } = [];
}

public sealed class ToolPolicyRuleOptions {
    public string Match { get; set; } = string.Empty;

    public string Action { get; set; } = ToolPolicyAction.Ask;
}
