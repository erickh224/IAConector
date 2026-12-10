using IAConector.Abstractions.Chat;

namespace IAConector.Infra.Telegram;

/// <summary>Un botón inline apretado. No es un <c>InboundChatMessage</c>: no pasa por el pipeline normal de mensajes.</summary>
public sealed class TelegramCallbackQuery {
    public required string Id { get; init; }
    public required string ChatId { get; init; }

    /// <summary>Tema del grupo donde estaba el botón; null en el chat privado y en el tema General.</summary>
    public long? ThreadId { get; init; }

    /// <summary>La conversación donde se apretó: chat y tema.</summary>
    public ChatAddress Address => new(ChatId, ThreadId);
    public required long MessageId { get; init; }
    public required string FromId { get; init; }
    public required string Data { get; init; }
}
