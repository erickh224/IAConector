namespace IAConector.Abstractions.Pairing;

public abstract record TelegramPairingSignal(long ChatId);

public sealed record TelegramStartCommand(long ChatId, string ChatType, string? ChatTitle, long UserId, string? FirstName, string? LastName, string? Username, string Payload) : TelegramPairingSignal(ChatId) {
    public bool IsPrivateChat => string.Equals(ChatType, TelegramChatTypes.Private, StringComparison.Ordinal);

    public bool IsGroupChat => ChatType is TelegramChatTypes.Group or TelegramChatTypes.Supergroup;
}

public sealed record TelegramBotMembershipChanged(long ChatId, string ChatType, string? ChatTitle, string Status) : TelegramPairingSignal(ChatId);

public sealed record TelegramChatMigrated(long ChatId, long NewChatId) : TelegramPairingSignal(ChatId);

public static class TelegramChatTypes {
    public const string Private = "private";
    public const string Group = "group";
    public const string Supergroup = "supergroup";
    public const string Channel = "channel";
}
