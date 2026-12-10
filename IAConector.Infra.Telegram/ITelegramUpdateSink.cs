using IAConector.Abstractions.Chat.Models;

namespace IAConector.Infra.Telegram;

/// <summary>Adónde va cada update que trae el long polling. Lo implementa el host; debe volver rápido para no frenar la entrada.</summary>
public interface ITelegramUpdateSink {
    Task OnMessageAsync(InboundChatMessage message, CancellationToken cancellationToken);

    Task OnCallbackAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken);
}
