namespace IAConector.Abstractions.Chat;

public enum TelegramMode {
    Private,
    Forum
}

public enum ForumSessionClosedAction {
    Close,

    Delete
}

public sealed class TelegramForumOptions {
    public const string SectionName = "Telegram";

    public TelegramMode Mode { get; set; } = TelegramMode.Private;

    public string ForumChatId { get; set; } = string.Empty;

    public List<string> ForumAllowedUserIds { get; set; } = [];

    public Dictionary<string, string> WorkspaceNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public ForumSessionClosedAction ForumOnSessionClosed { get; set; } = ForumSessionClosedAction.Close;

    public int SessionMissingSecondsBeforeClose { get; set; } = 60;

    public int SessionMissingCyclesBeforeClose { get; set; } = 2;

    public int EffectiveMissingCyclesBeforeClose => Math.Max(2, SessionMissingCyclesBeforeClose);

    public TimeSpan EffectiveMissingTimeBeforeClose => TimeSpan.FromSeconds(Math.Max(0, SessionMissingSecondsBeforeClose));

    public TopicStatusIconOptions TopicStatusIcons { get; set; } = new();

    public bool IsForumEnabled => Mode == TelegramMode.Forum && !string.IsNullOrWhiteSpace(ForumChatId);

    public bool IsForumChat(string? chatId) {
        return IsForumEnabled && string.Equals(chatId?.Trim(), ForumChatId.Trim(), StringComparison.Ordinal);
    }

    public IReadOnlyList<string> Validate() {
        if(Mode != TelegramMode.Forum) {
            return [];
        }

        if(string.IsNullOrWhiteSpace(ForumChatId)) {
            return ["Telegram:Mode es Forum pero falta Telegram:ForumChatId; el modo foro queda apagado."];
        }

        return ForumChatId.Trim().StartsWith("-100", StringComparison.Ordinal) && long.TryParse(ForumChatId.Trim(), out _)
            ? []
            : [$"Telegram:ForumChatId '{ForumChatId}' no parece el chat_id de un supergrupo (empieza con -100)."];
    }
}

public sealed class TopicStatusIconOptions {
    public bool Enabled { get; set; } = true;

    public string Working { get; set; } = "⚡";

    public string Blocked { get; set; } = "❗";

    public string Done { get; set; } = "✅";

    public string Idle { get; set; } = "💬";
}
