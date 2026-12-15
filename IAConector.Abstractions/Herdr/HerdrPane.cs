namespace IAConector.Abstractions.Herdr;

public sealed record HerdrPane(string PaneId, string TabId, string WorkspaceId, string Agent, string Cwd = "") {
    public bool HasAgent => Agent.Length > 0;
}
