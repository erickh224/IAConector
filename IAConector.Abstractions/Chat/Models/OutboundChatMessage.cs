namespace IAConector.Abstractions.Chat.Models;

public sealed class OutboundChatMessage {
    public ChatChannel Channel { get; init; }
    public string ConversationId { get; init; } = null!;
    public string? ReplyToMessageId { get; init; }
    public string Text { get; init; } = null!;

    public bool Silent { get; init; }

    public int SkipParts { get; init; }

    public IReadOnlyList<ChatButton> Buttons { get; init; } = [];
}
