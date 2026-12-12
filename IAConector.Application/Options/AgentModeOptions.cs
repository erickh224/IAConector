namespace IAConector.Application.Options;

public sealed class AgentModeOptions {
    public const string SectionName = "AgentMode";

    public string DefaultWorkingDirectory { get; set; } = string.Empty;

    public string PermissionMode { get; set; } = "auto";

    public int TimeoutSeconds { get; set; } = 1800;
}
