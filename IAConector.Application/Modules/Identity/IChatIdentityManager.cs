using IAConector.Domain.Models;

namespace IAConector.Application.Modules.Identity;

public interface IChatIdentityManager {
    /// <summary>Busca la identidad del canal; si no existe y <paramref name="autoRegister"/>, la crea como <c>pending</c>.</summary>
    Task<ChatIdentity?> ResolveIdentityAsync(string channel, string externalUserId, string? displayName, bool autoRegister, CancellationToken cancellationToken = default);

    /// <summary>Crea o actualiza un owner declarado en configuración. Idempotente.</summary>
    Task<ChatIdentity> EnsureOwnerAsync(string channel, string externalUserId, string? displayName, CancellationToken cancellationToken = default);

    /// <summary>Identidades esperando aprobación, de la más reciente a la más vieja.</summary>
    Task<List<ChatIdentity>> GetPendingIdentitiesAsync(int limit, CancellationToken cancellationToken = default);

    Task<ChatConversation?> GetConversationAsync(string channel, string externalConversationId, CancellationToken cancellationToken = default);

    /// <summary>Crea o actualiza la política de una conversación. Idempotente.</summary>
    Task<ChatConversation> UpsertConversationAsync(string channel, string externalConversationId, string kind, string status, string? title, string? minimumRole, CancellationToken cancellationToken = default);

    /// <summary>Registra el resultado del control de acceso sobre la identidad (last seen o motivo de rechazo).</summary>
    Task TrackAccessAsync(ChatIdentity identity, bool allowed, string outcome, CancellationToken cancellationToken = default);
}
