namespace Maxxa.Shared.Abstractions.Knowledge;

public interface ILocalKnowledgeStore {
    bool IsEnabled { get; }

    int MaxToolRounds { get; }

    int MaxSendFilesPerTurn { get; }

    Task<IReadOnlyList<LocalDocumentInfo>> ListAsync(string? relativeDirectory = null, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LocalDocumentSearchHit>> SearchAsync(string query, CancellationToken cancellationToken = default);

    Task<LocalDocumentContent> ReadAsync(string relativePath, CancellationToken cancellationToken = default);

    Task<LocalDocumentFile> OpenFileAsync(string relativePath, CancellationToken cancellationToken = default);
}
