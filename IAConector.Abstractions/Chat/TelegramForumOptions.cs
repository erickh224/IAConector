namespace IAConector.Abstractions.Chat;

public enum TelegramMode {
    Private,
    Forum
}

/// <summary>Qué hacer con el tema de una sesión de herdr que se cerró.</summary>
public enum ForumSessionClosedAction {
    /// <summary>Cerrar el tema: se conserva su historial y se reabre si el pane vuelve.</summary>
    Close,

    /// <summary>Borrar el tema con su historial: el grupo queda limpio, pero es irreversible. Requiere que el bot pueda borrar mensajes.</summary>
    Delete
}

/// <summary>
/// Modo de Telegram. Private (por defecto) es el chat 1:1 de siempre. Forum suma un grupo con temas:
/// el tema General es la vista global y cada sesión de herdr tiene su propio tema. El chat privado
/// sigue funcionando en paralelo. Lo leen el conector de Telegram y la aplicación.
/// </summary>
public sealed class TelegramForumOptions {
    public const string SectionName = "Telegram";

    public TelegramMode Mode { get; set; } = TelegramMode.Private;

    /// <summary>chat_id del supergrupo con temas (ej. -1001234567890).</summary>
    public string ForumChatId { get; set; } = string.Empty;

    /// <summary>from.id de quienes, además de los owners de ChatAccess, pueden escribir en el grupo.</summary>
    public List<string> ForumAllowedUserIds { get; set; } = [];

    /// <summary>Nombre corto por id de workspace de herdr (ej. "w3": "Soportes"), para nombrar los temas. Sin entrada se usa el id.</summary>
    public Dictionary<string, string> WorkspaceNames { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Qué hacer con el tema cuando su sesión se cierra. Close por defecto: conserva el historial y es reversible.</summary>
    public ForumSessionClosedAction ForumOnSessionClosed { get; set; } = ForumSessionClosedAction.Close;

    /// <summary>Segundos que una sesión debe faltar antes de cerrar su tema (además de <see cref="SessionMissingCyclesBeforeClose"/>).</summary>
    public int SessionMissingSecondsBeforeClose { get; set; } = 60;

    /// <summary>
    /// Ciclos seguidos del vigilante en que una sesión debe faltar antes de cerrar su tema, además de
    /// <see cref="SessionMissingSecondsBeforeClose"/>. Nunca menos de 2: una sola lista incompleta de herdr no cierra nada.
    /// </summary>
    public int SessionMissingCyclesBeforeClose { get; set; } = 2;

    public int EffectiveMissingCyclesBeforeClose => Math.Max(2, SessionMissingCyclesBeforeClose);

    public TimeSpan EffectiveMissingTimeBeforeClose => TimeSpan.FromSeconds(Math.Max(0, SessionMissingSecondsBeforeClose));

    public TopicStatusIconOptions TopicStatusIcons { get; set; } = new();

    public bool IsForumEnabled => Mode == TelegramMode.Forum && !string.IsNullOrWhiteSpace(ForumChatId);

    public bool IsForumChat(string? chatId) {
        return IsForumEnabled && string.Equals(chatId?.Trim(), ForumChatId.Trim(), StringComparison.Ordinal);
    }

    /// <summary>Problemas de configuración para avisar al arrancar. No detienen el bot: sin un ForumChatId válido el modo foro queda apagado.</summary>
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

/// <summary>
/// Ícono del tema de cada sesión según el estado de su agente en herdr. Cada valor es un emoji de los que Telegram
/// admite para temas (getForumTopicIconStickers) o directamente su custom_emoji_id. Vacío: ese estado no cambia el ícono.
/// </summary>
public sealed class TopicStatusIconOptions {
    public bool Enabled { get; set; } = true;

    public string Working { get; set; } = "⚡";

    public string Blocked { get; set; } = "❗";

    public string Done { get; set; } = "✅";

    public string Idle { get; set; } = "💬";
}
