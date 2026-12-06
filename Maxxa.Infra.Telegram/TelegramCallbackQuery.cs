namespace Maxxa.Infra.Telegram;

/// <summary>Un botón inline apretado. No es un <c>InboundChatMessage</c>: no pasa por el pipeline normal de mensajes.</summary>
public sealed class TelegramCallbackQuery {
    public required string Id { get; init; }
    public required string ChatId { get; init; }
    public required long MessageId { get; init; }
    public required string FromId { get; init; }
    public required string Data { get; init; }
}
