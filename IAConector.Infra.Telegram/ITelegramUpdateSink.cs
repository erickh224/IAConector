using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Pairing;

namespace IAConector.Infra.Telegram;

public interface ITelegramUpdateSink {
    Task OnMessageAsync(InboundChatMessage message, CancellationToken cancellationToken);

    Task OnCallbackAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken);

    Task<bool> OnPairingSignalAsync(TelegramPairingSignal signal, CancellationToken cancellationToken) {
        return Task.FromResult(false);
    }
}
