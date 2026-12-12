namespace IAConector.Abstractions.Persistence;

public enum SessionTopicState {
    Open,

    Closed,

    DeletedByUser,

    Silenced
}

public sealed record SessionTopicLink(string PaneId, long ThreadId, string Name, SessionTopicState State, bool RecreatedAfterDeletion = false, string TerminalId = "") {
    public bool IsOpen => State == SessionTopicState.Open;

    public string Key => TerminalId.Length > 0 ? TerminalId : PaneId;

    public SessionTopicLink AsDeletedByUser() {
        return this with { State = RecreatedAfterDeletion ? SessionTopicState.Silenced : SessionTopicState.DeletedByUser };
    }
}

public interface ISessionTopicMap {
    Task<IReadOnlyList<SessionTopicLink>> ListAsync(string channel, string chatId, CancellationToken cancellationToken = default);

    Task<SessionTopicLink?> FindByThreadAsync(string channel, string chatId, long threadId, CancellationToken cancellationToken = default);

    Task<SessionTopicLink?> FindBySessionAsync(string channel, string chatId, string terminalId, string paneId, CancellationToken cancellationToken = default);

    Task SaveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default);

    Task RemoveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default);
}
