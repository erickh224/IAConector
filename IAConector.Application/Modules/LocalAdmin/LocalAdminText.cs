using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.LocalAdmin;

public static class LocalAdminText {

    public static string Telegram(TelegramStatusInfo telegram) {
        return telegram.Mode switch {
            TelegramModes.Polling when telegram.Connected == true => $"conectado por polling (último contacto {telegram.LastContactAt?.ToLocalTime():HH:mm:ss})",
            TelegramModes.Polling => telegram.LastContactAt is { } last
                ? $"polling sin conexión (último contacto {last.ToLocalTime():yyyy-MM-dd HH:mm})"
                : "polling, todavía sin conectar",
            TelegramModes.Webhook => "por webhook",
            _ => "apagado"
        };
    }

    public static string Herdr(HerdrStatusInfo herdr) {
        if(!herdr.Enabled) {
            return "apagado";
        }

        return herdr.Reachable == true
            ? $"responde, {herdr.Sessions} {(herdr.Sessions == 1 ? "sesión" : "sesiones")}"
            : $"no responde ({herdr.Error})";
    }

    public static string Controller(ControllerStatusInfo controller) {
        return controller.State switch {
            ControllerStates.Open => $"«{controller.Name}» abierto",
            ControllerStates.Missing => $"«{controller.Name}» sin sesión abierta por ahora",
            ControllerStates.Unavailable => $"«{controller.Name}» no disponible (revisa el log)",
            _ => "apagado"
        };
    }

    public static string Duration(TimeSpan span) {
        if(span.TotalMinutes < 1) {
            return $"{(int)span.TotalSeconds} s";
        }

        if(span.TotalHours < 1) {
            return $"{(int)span.TotalMinutes} min";
        }

        return span.TotalDays < 1 ? $"{(int)span.TotalHours} h {span.Minutes} min" : $"{(int)span.TotalDays} d {span.Hours} h";
    }

    public static string RoleName(string? role) {
        return role switch {
            ChatRoles.Reader => "lector",
            ChatRoles.Operator => "operador",
            ChatRoles.Owner => "owner",
            null => "sin rol",
            _ => "invitado"
        };
    }

    public static string StateName(string state) {
        return state switch {
            AccessStates.Active => "activo",
            AccessStates.Blocked => "bloqueado",
            _ => "pendiente"
        };
    }

    public static string Display(AccessPersonInfo person) {
        var name = string.IsNullOrWhiteSpace(person.Name) ? "Sin nombre" : person.Name.Trim();
        return string.IsNullOrWhiteSpace(person.Username) ? name : $"{name} (@{person.Username})";
    }

    public static string ChangeDone(string operation, AccessPersonInfo changed) {
        return operation switch {
            LocalControlOperations.AccessBlock => $"Listo: {Display(changed)} quedó bloqueado. El bot lo ignora sin avisarle.",
            LocalControlOperations.AccessUnblock => changed.State == AccessStates.Active
                ? $"Listo: {Display(changed)} quedó desbloqueado y vuelve como {RoleName(changed.Role)}."
                : $"Listo: {Display(changed)} quedó desbloqueado y su solicitud vuelve a estar pendiente.",
            _ => $"Listo: {Display(changed)} ahora es {RoleName(changed.Role)}."
        };
    }
}
