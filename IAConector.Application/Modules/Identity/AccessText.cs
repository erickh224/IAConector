using IAConector.Domain.Models;
using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.Identity;

/// <summary>Cómo se nombra a una persona y su acceso en los mensajes al owner.</summary>
internal static class AccessText {

    public static string Name(ChatIdentity identity) {
        var name = string.IsNullOrWhiteSpace(identity.DisplayName) ? "Sin nombre" : identity.DisplayName.Trim();
        return string.IsNullOrWhiteSpace(identity.Username) ? name : $"{name} (@{identity.Username})";
    }

    public static string Role(ChatIdentity identity) {
        return identity.Principal?.Role switch {
            null => "sin rol",
            ChatRoles.Reader => "lector",
            ChatRoles.Operator => "operador",
            ChatRoles.Owner => "owner",
            _ => "invitado"
        };
    }

    public static string State(ChatIdentity identity) {
        if(identity.Status == ChatIdentityStatus.Blocked || identity.Principal?.Status == ChatPrincipalStatus.Blocked) {
            return "bloqueado";
        }

        return identity.Status == ChatIdentityStatus.Active && identity.Principal != null ? "activo" : "pendiente";
    }

    public static string Summary(ChatIdentity identity) {
        return $"{Name(identity)} · {identity.Channel} {identity.ExternalUserId} · {Role(identity)} · {State(identity)}";
    }
}
