namespace IAConector.Application.Options;

public sealed class WorkspaceOptions {
    public const string SectionName = "Workspaces";

    public List<WorkspaceRepositoryOptions> Repositories { get; set; } = [];
}

public sealed class WorkspaceRepositoryOptions {
    public string Name { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;
}
