namespace IAConector.Infra.ClaudeCode.Options;

public sealed class ClaudeCodeOptions {
    public const string SectionName = "ClaudeCode";

    public string ExecutablePath { get; set; } = "claude";

    public string PermissionMode { get; set; } = "auto";

    public List<string> DefaultAllowedTools { get; set; } = ["Read", "Edit", "Write", "Glob", "Grep", "Bash", "PowerShell", "WebFetch", "WebSearch"];

    public int DefaultTimeoutSeconds { get; set; } = 1800;
}
