namespace Maxxa.Shared.Abstractions.Chat;

public sealed record ChatButton(string Text, string CallbackData);

public interface IChatButtonPrompt {
    ChatChannel Channel { get; }

    Task SendWithButtonsAsync(string conversationId, string text, IReadOnlyList<ChatButton> buttons, CancellationToken cancellationToken = default);
}
