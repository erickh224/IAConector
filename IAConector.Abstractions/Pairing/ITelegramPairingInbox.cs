namespace IAConector.Abstractions.Pairing;

public interface ITelegramPairingInbox {
    Task<bool> HandleAsync(TelegramPairingSignal signal, CancellationToken cancellationToken = default);
}
