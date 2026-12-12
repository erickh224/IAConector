namespace IAConector.Abstractions.Agents;

public sealed class AgentTaskRequest {
    public required string Prompt { get; init; }

    public required string WorkingDirectory { get; init; }

    public string? ResumeSessionId { get; init; }

    public IReadOnlyList<string> AllowedTools { get; init; } = [];

    public string? PermissionMode { get; init; }

    public int TimeoutSeconds { get; init; } = 1800;
}
