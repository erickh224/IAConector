namespace IAConector.Abstractions.Chat;

public interface IChatTypingKeeper {
    ChatChannel Channel { get; }

    IDisposable Start(string conversationId);
}
