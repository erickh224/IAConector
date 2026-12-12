using IAConector.Domain.Models;
using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.Identity.Dtos;

public static class AccessStates {
    public const string Pending = "pending";
    public const string Active = "active";
    public const string Blocked = "blocked";

    public static string Of(ChatIdentity identity) {
        if(identity.Status == ChatIdentityStatus.Blocked || identity.Principal?.Status == ChatPrincipalStatus.Blocked) {
            return Blocked;
        }

        return identity.Status == ChatIdentityStatus.Active && identity.Principal != null ? Active : Pending;
    }
}

public sealed record AccessPerson(
    Guid Id,
    string? DisplayName,
    string? Username,
    string Channel,
    string ExternalUserId,
    string? Role,
    string State,
    DateTime? LastSeenAt,
    bool IsOwner,
    Guid? PrincipalId,
    string Version) {

    public static AccessPerson From(ChatIdentity identity, bool isConfiguredOwner) {
        return new AccessPerson(
            identity.Id,
            identity.DisplayName,
            identity.Username,
            identity.Channel,
            identity.ExternalUserId,
            identity.Principal?.Role,
            AccessStates.Of(identity),
            identity.LastSeenAt,
            isConfiguredOwner || identity.Principal?.Role == ChatRoles.Owner,
            identity.PrincipalId,
            VersionOf(identity));
    }

    public static string VersionOf(ChatIdentity identity) {
        return $"{identity.Status}|{identity.PrincipalId}|{identity.Principal?.Role}|{identity.Principal?.Status}";
    }
}

public sealed record AccessActor(string Name, string? Channel = null, string? ExternalUserId = null, Guid? PrincipalId = null) {
    public static AccessActor LocalAdmin { get; } = new("local admin");

    public bool IsLocal => Channel == null;

    public static AccessActor ChatOwner(string channel, string externalUserId, Guid? principalId) {
        return new AccessActor(externalUserId, channel, externalUserId, principalId);
    }
}

public enum AccessOperation {
    SetRole,
    Approve,
    ChangeRole,
    Block,
    Unblock
}

public sealed record AccessCommand(Guid PersonId, AccessOperation Operation, string? Role = null, string? ExpectedVersion = null);

public enum AccessChangeOutcome {
    Changed,
    Unchanged,
    NotFound,
    Stale,
    Protected,
    InvalidState,
    InvalidRole
}

public sealed record AccessChange(AccessChangeOutcome Outcome, AccessPerson? Person, bool WasWaiting = false);
