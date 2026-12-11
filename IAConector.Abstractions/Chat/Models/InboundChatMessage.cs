namespace IAConector.Abstractions.Chat.Models;

public sealed class InboundChatMessage {
    public string MessageId { get; init; } = null!;
    public ChatChannel Channel { get; init; }
    public string ConversationId { get; init; } = null!;

    /// <summary>Tema (hilo) dentro de la conversación, si el canal los tiene: hoy, los temas del grupo de Telegram en modo Forum.</summary>
    public long? ThreadId { get; init; }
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
    /// <summary>Mensaje al que este responde, si es una respuesta explícita.</summary>
    public string? ReplyToMessageId { get; init; }

    /// <summary>Texto citado o del mensaje respondido, recortado; null si no responde a nada.</summary>
    public string? QuotedText { get; init; }

    /// <summary>Álbum al que pertenece: Telegram manda cada foto o archivo de un álbum como un mensaje aparte con el mismo id.</summary>
    public string? MediaGroupId { get; init; }
}
