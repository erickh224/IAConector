using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.Identity.Dtos;

public sealed class ChatAccessDecision {
    public bool Allowed { get; init; }

    public string Outcome { get; init; } = ChatAccessOutcome.Unknown;

    public string Role { get; init; } = ChatRoles.Guest;
    public Guid? PrincipalId { get; init; }

    public string? ReplyText { get; init; }

    public string? Reason { get; init; }

    public static ChatAccessDecision Allow(string role, Guid? principalId) {
        return new ChatAccessDecision {
            Allowed = true,
            Outcome = ChatAccessOutcome.Allowed,
            Role = role,
            PrincipalId = principalId
        };
    }

    public static ChatAccessDecision Deny(string outcome, string reason, string? replyText = null) {
        return new ChatAccessDecision {
            Allowed = false,
            Outcome = outcome,
            Reason = reason,
            ReplyText = replyText
        };
    }
}
