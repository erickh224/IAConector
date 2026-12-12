using IAConector.Domain.Tools;

namespace IAConector.Application.Options;

public sealed class ChatAccessOptions {
    public const string SectionName = "ChatAccess";

    public bool Enabled { get; set; } = true;

    public bool AutoRegisterUnknown { get; set; } = true;

    public bool NotifyPending { get; set; } = true;

    public bool NotifyUnauthorized { get; set; }

    public bool AllowUnlistedGroups { get; set; }

    public string DefaultRole { get; set; } = ChatRoles.Reader;

    public string MinimumRole { get; set; } = ChatRoles.Reader;

    public List<ChatAccessOwnerOptions> Owners { get; set; } = [];

    public List<ChatAccessConversationOptions> Conversations { get; set; } = [];

    public bool IsOwner(string channel, string externalUserId) {
        return Owners.Any(x =>
            string.Equals(x.Channel?.Trim(), channel, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.ExternalUserId?.Trim(), externalUserId, StringComparison.Ordinal));
    }

    public IReadOnlyList<string> TelegramOwnerIds() {
        return Owners
            .Where(x => string.Equals(x.Channel?.Trim(), "Telegram", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(x.ExternalUserId))
            .Select(x => x.ExternalUserId.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}

public sealed class ChatAccessOwnerOptions {
    public string Channel { get; set; } = string.Empty;

    public string ExternalUserId { get; set; } = string.Empty;

    public string? DisplayName { get; set; }
}

public sealed class ChatAccessConversationOptions {
    public string Channel { get; set; } = string.Empty;
    public string ExternalConversationId { get; set; } = string.Empty;
    public string Kind { get; set; } = ChatConversationKind.Group;
    public string Status { get; set; } = ChatConversationStatus.Allowed;
    public string? Title { get; set; }

    public string? MinimumRole { get; set; }
}
