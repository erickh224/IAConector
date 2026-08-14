using IAConector.Domain.Tools;

namespace IAConector.Domain.Services.Security;

/// <summary>
/// Quién pidió el trabajo que se está ejecutando en este scope. Análogo a <see cref="ICurrentUserContext"/>
/// pero para los canales de chat. Lo publica la capa de acceso y lo consumen las herramientas
/// para decidir permisos, en vez de ir pasando el remitente por parámetro.
/// </summary>
public interface ICurrentChatUser {
    bool IsAuthenticated { get; }
    string? Channel { get; }
    string? ExternalUserId { get; }
    string? DisplayName { get; }
    Guid? PrincipalId { get; }
    string Role { get; }
    string? ConversationId { get; }
    bool IsGroupConversation { get; }

    bool IsAtLeast(string minimumRole);
    void Set(ChatUserContext context);
    void Clear();
}

public sealed class ChatUserContext {
    public required string Channel { get; init; }
    public required string ExternalUserId { get; init; }
    public string? DisplayName { get; init; }
    public Guid? PrincipalId { get; init; }
    public string Role { get; init; } = ChatRoles.Guest;
    public string? ConversationId { get; init; }
    public bool IsGroupConversation { get; init; }
}
