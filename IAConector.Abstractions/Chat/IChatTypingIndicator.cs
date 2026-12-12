namespace IAConector.Abstractions.Chat;

public interface IChatTypingIndicator {
    ChatChannel Channel { get; }

    Task SendTypingAsync(string conversationId, CancellationToken cancellationToken = default);
}
