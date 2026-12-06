using IAConector.Application.Modules.Workspaces.Dtos;

namespace IAConector.Application.Modules.Workspaces;

public interface IWorkspaceCatalogManager {
    IReadOnlyList<WorkspaceRepositorySummary> ListRepositories();

    /// <summary>Path absoluto y validado (existe en disco) para el nombre dado. Null si no está en el catálogo.</summary>
    string? ResolvePath(string repositoryName);
}
