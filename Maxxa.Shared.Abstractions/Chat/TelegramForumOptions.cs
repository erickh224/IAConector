namespace Maxxa.Shared.Abstractions.Chat;

public enum TelegramMode {
    Private,
    Forum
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

    /// <summary>Cerrar (nunca borrar) el tema de una sesión que ya no está abierta; se reabre si vuelve.</summary>
    public bool CloseTopicsOfClosedSessions { get; set; } = true;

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
