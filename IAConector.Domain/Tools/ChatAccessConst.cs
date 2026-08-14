namespace IAConector.Domain.Tools;

/// <summary>Estados de una identidad de canal (una cuenta concreta en Telegram, WhatsApp, etc.).</summary>
public static class ChatIdentityStatus {
    public const string Pending = "pending";
    public const string Active = "active";
    public const string Blocked = "blocked";
}

/// <summary>Estados de un principal (la persona, independiente del canal).</summary>
public static class ChatPrincipalStatus {
    public const string Active = "active";
    public const string Blocked = "blocked";
}

/// <summary>
/// Roles del chat, ordenados de menor a mayor privilegio.
/// El permiso efectivo de una acción es siempre min(rol, política de la herramienta).
/// </summary>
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

    /// <summary>True si <paramref name="role"/> tiene al menos el privilegio de <paramref name="minimumRole"/>.</summary>
    public static bool IsAtLeast(string? role, string minimumRole) {
        var rank = Rank(role);
        return rank >= 0 && rank >= Rank(minimumRole);
    }

    public static string Normalize(string? role) {
        return IsKnown(role) ? role!.ToLowerInvariant() : Guest;
    }
}

/// <summary>Tipo de conversación, para distinguir 1:1 de grupos/espacios compartidos.</summary>
public static class ChatConversationKind {
    public const string Direct = "direct";
    public const string Group = "group";
}

/// <summary>Estado de la política de una conversación (allowlist de grupos).</summary>
public static class ChatConversationStatus {
    public const string Pending = "pending";
    public const string Allowed = "allowed";
    public const string Blocked = "blocked";
}

/// <summary>Estados de una sesión de conversación.</summary>
public static class AgentSessionStatus {
    public const string Active = "active";
    public const string Closed = "closed";
}

/// <summary>Motivos de cierre de una sesión.</summary>
public static class AgentSessionClosedReason {
    public const string UserCommand = "user_command";
    public const string IdleTimeout = "idle_timeout";
}

/// <summary>Resultado de la evaluación de acceso. Se persiste en la auditoría.</summary>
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
