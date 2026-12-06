namespace Maxxa.Shared.Abstractions.Agents;

public sealed class AgentTaskRequest {
    public required string Prompt { get; init; }

    /// <summary>Ya validado contra el catálogo de workspaces — nunca viene directo del modelo.</summary>
    public required string WorkingDirectory { get; init; }

    /// <summary>session_id de una corrida anterior, para continuar la misma tarea.</summary>
    public string? ResumeSessionId { get; init; }

    /// <summary>Vacío = usa el default de <c>ClaudeCodeOptions</c>.</summary>
    public IReadOnlyList<string> AllowedTools { get; init; } = [];

    /// <summary>Null = usa el default de <c>ClaudeCodeOptions</c>. Ej. "acceptEdits" para tareas acotadas, "bypassPermissions" para modo agente.</summary>
    public string? PermissionMode { get; init; }

    public int TimeoutSeconds { get; init; } = 1800;
}
