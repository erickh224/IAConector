namespace IAConector.Abstractions.Chat;

public sealed record ChatButton(string Text, string CallbackData) {
    public string? Url { get; init; }

    public static ChatButton Link(string text, string url) => new(text, string.Empty) { Url = url };
}

public interface IChatButtonPrompt {
    ChatChannel Channel { get; }

    Task SendWithButtonsAsync(string conversationId, string text, IReadOnlyList<ChatButton> buttons, CancellationToken cancellationToken = default);
}

public interface IChatKeyboardPrompt {
    ChatChannel Channel { get; }

    Task SendKeyboardAsync(string conversationId, string text, IReadOnlyList<IReadOnlyList<ChatButton>> rows, string? replyToMessageId, CancellationToken cancellationToken = default);
}
