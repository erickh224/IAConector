using IAConector.Domain.Models;

namespace IAConector.Application.Modules.Identity;

public interface IChatIdentityManager {
    Task<ChatIdentity?> FindIdentityAsync(string channel, string externalUserId, string? displayName, string? username, CancellationToken cancellationToken = default);

    Task<ChatIdentity> RegisterPendingAsync(string channel, string externalUserId, string? displayName, string? username, CancellationToken cancellationToken = default);

    Task<int> CountPendingAsync(CancellationToken cancellationToken = default);

    Task<ChatIdentity?> GetIdentityAsync(Guid identityId, CancellationToken cancellationToken = default);

    Task<List<ChatIdentity>> ListIdentitiesAsync(bool pendingOnly, int limit, CancellationToken cancellationToken = default);

    Task ApplyRoleAsync(ChatIdentity identity, string role, string approvedBy, CancellationToken cancellationToken = default);

    Task BlockAsync(ChatIdentity identity, CancellationToken cancellationToken = default);

    Task UnblockAsync(ChatIdentity identity, CancellationToken cancellationToken = default);

    /// <summary>Crea o actualiza un owner declarado en configuración. Idempotente.</summary>
    Task<ChatIdentity> EnsureOwnerAsync(string channel, string externalUserId, string? displayName, CancellationToken cancellationToken = default);

    Task<ChatConversation?> GetConversationAsync(string channel, string externalConversationId, CancellationToken cancellationToken = default);

    /// <summary>Crea o actualiza la política de una conversación. Idempotente.</summary>
    Task<ChatConversation> UpsertConversationAsync(string channel, string externalConversationId, string kind, string status, string? title, string? minimumRole, CancellationToken cancellationToken = default);

    /// <summary>Registra el resultado del control de acceso sobre la identidad (last seen o motivo de rechazo).</summary>
    Task TrackAccessAsync(ChatIdentity identity, bool allowed, string outcome, CancellationToken cancellationToken = default);
}
