using IAConector.Domain.Tools;

namespace IAConector.Application.Options;

/// <summary>
/// Control de acceso al asistente, común a todos los canales.
/// Diseñado <b>fail-closed</b>: sin owners configurados y sin identidades activas, no pasa nadie.
/// </summary>
public sealed class ChatAccessOptions {
    public const string SectionName = "ChatAccess";

    /// <summary>
    /// <c>false</c> desactiva TODO el control de acceso: cualquiera puede usar el bot.
    /// Sólo para desarrollo local aislado; deja un warning en el log al arrancar.
    /// </summary>
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Registra a los remitentes desconocidos como <c>pending</c> y les avisa a los owners de Telegram, con botones para
    /// aprobarlos o bloquearlos. Con <c>false</c> se los ignora en silencio, sin dejar rastro en base (solo log).
    /// </summary>
    public bool AutoRegisterUnknown { get; set; } = true;

    /// <summary>Avisar al remitente que su solicitud quedó pendiente de aprobación.</summary>
    public bool NotifyPending { get; set; } = true;

    /// <summary>
    /// Responder a los no autorizados. Por defecto <c>false</c>: silencio, para no confirmarle
    /// a un desconocido que el bot existe y está vivo.
    /// </summary>
    public bool NotifyUnauthorized { get; set; }

    /// <summary>
    /// Permitir conversaciones grupales que no estén explícitamente autorizadas.
    /// Por defecto <c>false</c>: en un grupo hay N personas, y autorizar el grupo no las autoriza a todas.
    /// </summary>
    public bool AllowUnlistedGroups { get; set; }

    /// <summary>Rol asignado a una identidad al aprobarla, si no se indica otro.</summary>
    public string DefaultRole { get; set; } = ChatRoles.Reader;

    /// <summary>Rol mínimo para que el asistente procese un mensaje.</summary>
    public string MinimumRole { get; set; } = ChatRoles.Reader;

    /// <summary>
    /// Owners de bootstrap. Se crean/actualizan en base al arrancar y en cada mensaje suyo.
    /// Es la única forma de que exista el primer administrador: que el primero que escriba
    /// se autoproclame sería un agujero.
    /// </summary>
    public List<ChatAccessOwnerOptions> Owners { get; set; } = [];

    /// <summary>Conversaciones (grupos/espacios) permitidas desde configuración.</summary>
    public List<ChatAccessConversationOptions> Conversations { get; set; } = [];

    public bool IsOwner(string channel, string externalUserId) {
        return Owners.Any(x =>
            string.Equals(x.Channel?.Trim(), channel, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.ExternalUserId?.Trim(), externalUserId, StringComparison.Ordinal));
    }

    /// <summary>Los owners de Telegram: su chat privado con el bot tiene el mismo id que su usuario.</summary>
    public IReadOnlyList<string> TelegramOwnerIds() {
        return Owners
            .Where(x => string.Equals(x.Channel?.Trim(), "Telegram", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(x.ExternalUserId))
            .Select(x => x.ExternalUserId.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }
}

public sealed class ChatAccessOwnerOptions {
    /// <summary>Nombre del canal: <c>Telegram</c>, <c>WhatsApp</c>, <c>GoogleChat</c>.</summary>
    public string Channel { get; set; } = string.Empty;

    /// <summary>Id del canal. En Telegram, el <c>from.id</c> numérico — nunca el @username.</summary>
    public string ExternalUserId { get; set; } = string.Empty;

    public string? DisplayName { get; set; }
}

public sealed class ChatAccessConversationOptions {
    public string Channel { get; set; } = string.Empty;
    public string ExternalConversationId { get; set; } = string.Empty;
    public string Kind { get; set; } = ChatConversationKind.Group;
    public string Status { get; set; } = ChatConversationStatus.Allowed;
    public string? Title { get; set; }

    /// <summary>Rol mínimo exigido dentro de esta conversación (opcional).</summary>
    public string? MinimumRole { get; set; }
}
