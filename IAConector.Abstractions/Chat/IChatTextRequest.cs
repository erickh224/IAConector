namespace IAConector.Abstractions.Chat;

public interface IChatTextRequest {
    ChatChannel Channel { get; }

    Task RequestTextAsync(string conversationId, string text, string placeholder, CancellationToken cancellationToken = default);
}
