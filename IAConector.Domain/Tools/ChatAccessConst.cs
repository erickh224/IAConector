namespace IAConector.Domain.Tools;

public static class ChatIdentityStatus {
    public const string Pending = "pending";
    public const string Active = "active";
    public const string Blocked = "blocked";
}

public static class ChatPrincipalStatus {
    public const string Active = "active";
    public const string Blocked = "blocked";
}

public static class ChatRoles {
    public const string Guest = "guest";
    public const string Reader = "reader";
    public const string Operator = "operator";
    public const string Owner = "owner";

    private static readonly string[] _ranked = [Guest, Reader, Operator, Owner];

    public static int Rank(string? role) {
        if(string.IsNullOrWhiteSpace(role)) {
            return -1;
        }
        return Array.FindIndex(_ranked, x => x.Equals(role, StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsKnown(string? role) {
        return Rank(role) >= 0;
    }

    public static bool IsAtLeast(string? role, string minimumRole) {
        var rank = Rank(role);
        return rank >= 0 && rank >= Rank(minimumRole);
    }

    public static string Normalize(string? role) {
        return IsKnown(role) ? role!.ToLowerInvariant() : Guest;
    }
}

public static class ChatConversationKind {
    public const string Direct = "direct";
    public const string Group = "group";
}

public static class ChatConversationStatus {
    public const string Pending = "pending";
    public const string Allowed = "allowed";
    public const string Blocked = "blocked";
}

public static class AgentSessionStatus {
    public const string Active = "active";
    public const string Closed = "closed";
}

public static class AgentSessionClosedReason {
    public const string UserCommand = "user_command";
    public const string IdleTimeout = "idle_timeout";
}

public static class ChatAccessOutcome {
    public const string Allowed = "allowed";
    public const string Unknown = "unknown_identity";
    public const string Pending = "pending_approval";
    public const string Blocked = "blocked";
    public const string PrincipalBlocked = "principal_blocked";
    public const string ConversationNotAllowed = "conversation_not_allowed";
    public const string InsufficientRole = "insufficient_role";
    public const string ChannelDisabled = "channel_disabled";
}
