namespace IAConector.Abstractions.Herdr;

public interface IHerdrClient {
    Task<IReadOnlyList<HerdrAgent>> ListAgentsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HerdrTab>> ListTabsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HerdrPane>> ListPanesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<HerdrWorkspace>> ListWorkspacesAsync(CancellationToken cancellationToken = default);

    Task<string> ReadAsync(string paneId, int lines, HerdrReadSource source, CancellationToken cancellationToken = default);

    Task PromptAsync(string paneId, string text, CancellationToken cancellationToken = default);

    Task SendKeysAsync(string paneId, IReadOnlyList<string> keys, CancellationToken cancellationToken = default);

    Task TypeWithoutSubmittingAsync(string paneId, string text, CancellationToken cancellationToken = default);

    Task<string> CreateTabAsync(string workspaceId, string cwd, string label, CancellationToken cancellationToken = default);

    Task StartAgentAsync(string paneId, string name, CancellationToken cancellationToken = default);

    Task CloseTabAsync(string tabId, CancellationToken cancellationToken = default);
}
