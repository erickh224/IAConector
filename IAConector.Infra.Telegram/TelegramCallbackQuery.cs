using IAConector.Abstractions.Chat;

namespace IAConector.Infra.Telegram;

public sealed class TelegramCallbackQuery {
    public required string Id { get; init; }
    public required string ChatId { get; init; }

    public long? ThreadId { get; init; }

    public ChatAddress Address => new(ChatId, ThreadId);
    public required long MessageId { get; init; }
    public required string FromId { get; init; }
    public required string Data { get; init; }
}
