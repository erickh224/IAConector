using IAConector.Application.Modules.Workspaces.Dtos;

namespace IAConector.Application.Modules.Workspaces;

public interface IWorkspaceCatalogManager {
    IReadOnlyList<WorkspaceRepositorySummary> ListRepositories();

    string? ResolvePath(string repositoryName);
}
