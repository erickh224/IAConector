namespace IAConector.Abstractions.Chat;

public interface IChatTopicGateway {
    ChatChannel Channel { get; }

    Task<long> CreateTopicAsync(string chatId, string name, CancellationToken cancellationToken = default);

    Task RenameTopicAsync(ChatAddress topic, string name, CancellationToken cancellationToken = default);

    Task CloseTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default);

    Task ReopenTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default);

    Task DeleteTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, string>> GetTopicIconsAsync(CancellationToken cancellationToken = default);

    Task<bool> SetTopicIconAsync(ChatAddress topic, string iconId, CancellationToken cancellationToken = default);
}

public sealed class ChatTopicNotFoundException : Exception {
    public ChatTopicNotFoundException(string message) : base(message) {
    }
}
