namespace Maxxa.Shared.Abstractions.Chat.Models;

public sealed class OutboundChatMessage {
    public ChatChannel Channel { get; init; }
    public string ConversationId { get; init; } = null!;
    public string? ReplyToMessageId { get; init; }
    public string Text { get; init; } = null!;
}
