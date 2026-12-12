using IAConector.Abstractions.Chat.Models;

namespace IAConector.Infra.Telegram;

public interface ITelegramUpdateSink {
    Task OnMessageAsync(InboundChatMessage message, CancellationToken cancellationToken);

    Task OnCallbackAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken);
}
