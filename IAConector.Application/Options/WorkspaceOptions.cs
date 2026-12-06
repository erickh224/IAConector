namespace IAConector.Application.Options;

/// <summary>
/// Catálogo de repos que el agente local (Fase 4) puede tocar. El modelo elige por <c>Name</c>,
/// nunca por path directo — eso elimina de un saque el path traversal en la tool <c>run_agent_task</c>.
/// </summary>
public sealed class WorkspaceOptions {
    public const string SectionName = "Workspaces";

    public List<WorkspaceRepositoryOptions> Repositories { get; set; } = [];
}

public sealed class WorkspaceRepositoryOptions {
    /// <summary>Único. Es lo único que puede mandar el modelo en <c>run_agent_task</c>.</summary>
    public string Name { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;
}
