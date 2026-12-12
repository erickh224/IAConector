namespace IAConector.Abstractions.Chat;

public interface IChatReactions {
    ChatChannel Channel { get; }

    Task<bool> ReactAsync(string conversationId, string messageId, string emoji, CancellationToken cancellationToken = default);
}

public static class ChatReactionEmojis {
    public const string Seen = "👀";
    public const string Done = "👍";

    public const string Queued = "🫡";
}
