namespace IAConector.Abstractions.Chat;

public sealed record ChatButton(string Text, string CallbackData) {
    /// <summary>Si está, el botón abre este enlace en vez de mandar <see cref="CallbackData"/>.</summary>
    public string? Url { get; init; }

    public static ChatButton Link(string text, string url) => new(text, string.Empty) { Url = url };
}

public interface IChatButtonPrompt {
    ChatChannel Channel { get; }

    Task SendWithButtonsAsync(string conversationId, string text, IReadOnlyList<ChatButton> buttons, CancellationToken cancellationToken = default);
}

/// <summary>Mensaje con botones en filas (varios por fila), de callback o de enlace. Responde al mensaje indicado, si se da.</summary>
public interface IChatKeyboardPrompt {
    ChatChannel Channel { get; }

    Task SendKeyboardAsync(string conversationId, string text, IReadOnlyList<IReadOnlyList<ChatButton>> rows, string? replyToMessageId, CancellationToken cancellationToken = default);
}
