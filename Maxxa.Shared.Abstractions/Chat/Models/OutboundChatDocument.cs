namespace Maxxa.Shared.Abstractions.Chat.Models;

public sealed class OutboundChatDocument {
    public ChatChannel Channel { get; init; }
    public string ConversationId { get; init; } = null!;
    public string? ReplyToMessageId { get; init; }
    public string FileName { get; init; } = null!;
    public string? Caption { get; init; }
    public byte[] Content { get; init; } = [];
    public string? MimeType { get; init; }
}
