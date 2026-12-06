using IAConector.Application.Modules.Workspaces.Dtos;
using IAConector.Application.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.Workspaces;

internal class WorkspaceCatalogManager : IWorkspaceCatalogManager {

    private readonly IOptionsMonitor<WorkspaceOptions> _options;

    public WorkspaceCatalogManager(IOptionsMonitor<WorkspaceOptions> options) {
        _options = options;
    }

    public IReadOnlyList<WorkspaceRepositorySummary> ListRepositories() {
        return _options.CurrentValue.Repositories
            .Where(r => !string.IsNullOrWhiteSpace(r.Name) && !string.IsNullOrWhiteSpace(r.Path))
            .Select(r => new WorkspaceRepositorySummary { Name = r.Name, Path = r.Path })
            .ToList();
    }

    public string? ResolvePath(string repositoryName) {
        var repository = _options.CurrentValue.Repositories
            .FirstOrDefault(r => r.Name.Equals(repositoryName, StringComparison.OrdinalIgnoreCase));

        if(repository == null || string.IsNullOrWhiteSpace(repository.Path) || !Directory.Exists(repository.Path)) {
            return null;
        }

        return Path.GetFullPath(repository.Path);
    }
}
