namespace IAConector.Abstractions.Pairing;

public sealed record TelegramPairingChat(long ChatId, string Type, string? Title, bool IsForum, long? MigratedToChatId);

public sealed record TelegramPairingRights(string Status, bool CanManageTopics, bool CanDeleteMessages) {
    public bool IsAdministrator => Status is "administrator" or "creator";
}

public interface ITelegramPairingApi {
    bool IsAvailable { get; }

    Task<string?> GetBotUsernameAsync(CancellationToken cancellationToken = default);

    Task<TelegramPairingChat?> GetChatAsync(long chatId, CancellationToken cancellationToken = default);

    Task<TelegramPairingRights?> GetBotRightsAsync(long chatId, CancellationToken cancellationToken = default);

    Task SendTextAsync(long chatId, string text, CancellationToken cancellationToken = default);
}
