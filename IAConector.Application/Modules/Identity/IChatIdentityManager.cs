using IAConector.Domain.Models;

namespace IAConector.Application.Modules.Identity;

public interface IChatIdentityManager {
    /// <summary>La identidad del canal con su principal, con el nombre y el @usuario al día; null si no existe.</summary>
    Task<ChatIdentity?> FindIdentityAsync(string channel, string externalUserId, string? displayName, string? username, CancellationToken cancellationToken = default);

    /// <summary>Registra a un desconocido como <c>pending</c>. El índice único (canal, id) impide duplicarlo.</summary>
    Task<ChatIdentity> RegisterPendingAsync(string channel, string externalUserId, string? displayName, string? username, CancellationToken cancellationToken = default);

    /// <summary>Solicitudes sin aprobar: identidades <c>pending</c> sin principal.</summary>
    Task<int> CountPendingAsync(CancellationToken cancellationToken = default);

    Task<ChatIdentity?> GetIdentityAsync(Guid identityId, CancellationToken cancellationToken = default);

    /// <summary>Identidades con su principal, de la vista más reciente a la más vieja; con <paramref name="pendingOnly"/>, solo las solicitudes sin aprobar.</summary>
    Task<List<ChatIdentity>> ListIdentitiesAsync(bool pendingOnly, int limit, CancellationToken cancellationToken = default);

    /// <summary>Activa la identidad con ese rol: le crea un principal si no tenía y la desbloquea si estaba bloqueada.</summary>
    Task ApplyRoleAsync(ChatIdentity identity, string role, string approvedBy, CancellationToken cancellationToken = default);

    /// <summary>Bloquea la identidad: el bot la ignora en silencio desde el próximo mensaje.</summary>
    Task BlockAsync(ChatIdentity identity, CancellationToken cancellationToken = default);

    /// <summary>Crea o actualiza un owner declarado en configuración. Idempotente.</summary>
    Task<ChatIdentity> EnsureOwnerAsync(string channel, string externalUserId, string? displayName, CancellationToken cancellationToken = default);

    Task<ChatConversation?> GetConversationAsync(string channel, string externalConversationId, CancellationToken cancellationToken = default);

    /// <summary>Crea o actualiza la política de una conversación. Idempotente.</summary>
    Task<ChatConversation> UpsertConversationAsync(string channel, string externalConversationId, string kind, string status, string? title, string? minimumRole, CancellationToken cancellationToken = default);

    /// <summary>Registra el resultado del control de acceso sobre la identidad (last seen o motivo de rechazo).</summary>
    Task TrackAccessAsync(ChatIdentity identity, bool allowed, string outcome, CancellationToken cancellationToken = default);
}
