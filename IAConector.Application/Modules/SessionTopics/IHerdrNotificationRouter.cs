using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;

namespace IAConector.Application.Modules.SessionTopics;

public sealed record ChatRecipient(ChatChannel Channel, string ConversationId);

/// <summary>
/// A quién avisar de lo que pasa en una sesión: a su tema en modo Forum, y si no tiene, a los owners por privado.
/// Una sesión cuyo tema borraron a mano no cae al privado: se le recrea el tema una vez o queda silenciada.
/// </summary>
public interface IHerdrNotificationRouter {
    bool CanNotify { get; }

    Task<IReadOnlyList<ChatRecipient>> ResolveAsync(HerdrSession session, CancellationToken cancellationToken = default);

    /// <summary>Destino de reemplazo cuando el envío al tema falló porque ya no existe; null si la sesión queda silenciada.</summary>
    Task<ChatRecipient?> ReplaceMissingTopicAsync(HerdrSession session, CancellationToken cancellationToken = default);

    bool IsOwner(ChatChannel channel, string userId);

    ChatRecipient? TopicOf(SessionTopicLink link);
}
