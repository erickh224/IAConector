namespace Maxxa.Shared.Abstractions.Chat.Models;

public sealed class InboundChatMessage {
    public string MessageId { get; init; } = null!;
    public ChatChannel Channel { get; init; }
    public string ConversationId { get; init; } = null!;
    public ChatUser Sender { get; init; } = null!;
    public string? Text { get; init; }
    public IReadOnlyList<ChatAttachment> Attachments { get; init; } = [];
    public bool IsBotMentioned { get; init; }

    /// <summary>
    /// True si la conversación es grupal (grupo, canal o espacio compartido).
    /// El control de acceso lo usa para exigir allowlist de conversación además de remitente autorizado:
    /// autorizar un grupo no autoriza a las N personas que están adentro.
    /// </summary>
    public bool IsGroupConversation { get; init; }

    public DateTime ReceivedAtUtc { get; init; }
    public string? ReplyToMessageId { get; init; }
}
