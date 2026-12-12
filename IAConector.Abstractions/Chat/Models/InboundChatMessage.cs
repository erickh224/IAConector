namespace IAConector.Abstractions.Chat.Models;

public sealed class InboundChatMessage {
    public string MessageId { get; init; } = null!;
    public ChatChannel Channel { get; init; }
    public string ConversationId { get; init; } = null!;

    public long? ThreadId { get; init; }
    public ChatUser Sender { get; init; } = null!;
    public string? Text { get; init; }
    public IReadOnlyList<ChatAttachment> Attachments { get; init; } = [];
    public bool IsBotMentioned { get; init; }

    public bool IsGroupConversation { get; init; }

    public DateTime ReceivedAtUtc { get; init; }
    public string? ReplyToMessageId { get; init; }

    public string? QuotedText { get; init; }

    public string? MediaGroupId { get; init; }

    public string? TopicName { get; init; }
}
