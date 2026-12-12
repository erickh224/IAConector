using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.Identity;

internal static class AccessText {

    public static string Name(AccessPerson person) {
        var name = string.IsNullOrWhiteSpace(person.DisplayName) ? "Sin nombre" : person.DisplayName.Trim();
        return string.IsNullOrWhiteSpace(person.Username) ? name : $"{name} (@{person.Username})";
    }

    public static string Role(string? role) {
        return role switch {
            null => "sin rol",
            ChatRoles.Reader => "lector",
            ChatRoles.Operator => "operador",
            ChatRoles.Owner => "owner",
            _ => "invitado"
        };
    }

    public static string State(string state) {
        return state switch {
            AccessStates.Blocked => "bloqueado",
            AccessStates.Active => "activo",
            _ => "pendiente"
        };
    }

    public static string Summary(AccessPerson person) {
        return $"{Name(person)} · {person.Channel} {person.ExternalUserId} · {Role(person.Role)} · {State(person.State)}";
    }
}
