using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.Identity.Dtos;

/// <summary>Resultado del control de acceso para un mensaje entrante.</summary>
public sealed class ChatAccessDecision {
    public bool Allowed { get; init; }

    /// <summary>Ver <see cref="ChatAccessOutcome"/>.</summary>
    public string Outcome { get; init; } = ChatAccessOutcome.Unknown;

    public string Role { get; init; } = ChatRoles.Guest;
    public Guid? PrincipalId { get; init; }

    /// <summary>Mensaje para el remitente. <c>null</c> = no responder (silencio deliberado).</summary>
    public string? ReplyText { get; init; }

    /// <summary>Detalle para el log, no para el usuario.</summary>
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
