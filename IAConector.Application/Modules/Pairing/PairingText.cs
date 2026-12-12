using IAConector.Abstractions.LocalControl;

namespace IAConector.Application.Modules.Pairing;

public static class PairingText {

    public const string InvalidCode = "Este enlace no es válido o ya venció. Genera uno nuevo desde IAConector en tu PC.";

    public const string OwnerSaveFailedReply = "No pude terminar la vinculación en el PC. Revisa la app de IAConector.";

    public const string BotFatherUrl = "https://t.me/BotFather";

    public static string OwnerWelcome(string? name) {
        var greeting = string.IsNullOrWhiteSpace(name) ? "¡Hola!" : $"¡Hola, {name}!";
        return $"{greeting} Quedaste vinculado como dueño de este asistente. Ya puedes escribirme aquí.";
    }

    public static string WrongChat(string kind) {
        return kind == PairingKinds.Owner
            ? "El código de dueño llegó a un grupo y no al chat privado con el bot, así que lo anulé: alguien más pudo verlo. Genera uno nuevo."
            : "El código del grupo llegó a un chat privado y no a un grupo, así que lo anulé. Genera uno nuevo.";
    }

    public static string GroupNotice(string state, IReadOnlyList<string> missingRights) {
        return state switch {
            PairingStates.NeedsTopics => "¡Hola! Ya estoy en este grupo. Para terminar, activa «Temas» en la configuración del grupo "
                + "(toca el nombre del grupo → Editar → Temas). Te aviso aquí cuando lo detecte.",
            PairingStates.NeedsRights => $"Los temas ya están activos. Ahora hazme administrador con {DescribeRights(missingRights)} "
                + "(toca el nombre del grupo → Administradores).",
            PairingStates.Done => "Listo: este grupo quedó vinculado con IAConector y cada sesión tendrá su propio tema. "
                + "El bot se reinicia en tu PC para empezar a usarlo." + DeleteHint(missingRights),
            _ => "La vinculación de este grupo no terminó. Genera un enlace nuevo desde IAConector en tu PC."
        };
    }

    public static string Status(string kind, string state, PairedOwnerInfo? owner, PairedGroupInfo? group, string? problem) {
        return state switch {
            PairingStates.Waiting when kind == PairingKinds.Owner => "Escanea el código con tu teléfono y toca «Iniciar» en Telegram.",
            PairingStates.Waiting => "Escanea el código con tu teléfono, elige o crea el grupo y confirma que el bot sea administrador.",
            PairingStates.NeedsTopics => $"El grupo {Title(group)} quedó vinculado, pero le faltan los temas: actívalos en Telegram (nombre del grupo → Editar → Temas). Lo reviso solo.",
            PairingStates.NeedsRights => $"El grupo {Title(group)} ya tiene temas. Falta que el bot sea administrador con {DescribeRights(group?.MissingRights ?? [])}.",
            PairingStates.Done when kind == PairingKinds.Owner => $"Vinculado: {Who(owner)}.",
            PairingStates.Done => $"Grupo {Title(group)} listo, con temas y permisos.{DeleteHint(group?.MissingRights ?? [])}",
            PairingStates.Expired => "El código venció sin usarse: genera uno nuevo.",
            PairingStates.Cancelled => "Vinculación cancelada.",
            _ => problem ?? "La vinculación falló."
        };
    }

    public static string RightLabel(string right) {
        return right switch {
            TelegramAdminRights.ManageTopics => "«Gestionar temas»",
            TelegramAdminRights.DeleteMessages => "«Eliminar mensajes»",
            _ => $"«{right}»"
        };
    }

    public static string DescribeRights(IReadOnlyList<string> rights) {
        var labels = rights.Select(RightLabel).ToList();
        return labels.Count switch {
            0 => "sus permisos",
            1 => $"el permiso {labels[0]}",
            _ => $"los permisos {string.Join(", ", labels[..^1])} y {labels[^1]}"
        };
    }

    private static string DeleteHint(IReadOnlyList<string> missingRights) {
        return missingRights.Contains(TelegramAdminRights.DeleteMessages)
            ? " Si además le das «Eliminar mensajes», el bot podrá borrar los temas de las sesiones cerradas."
            : string.Empty;
    }

    private static string Title(PairedGroupInfo? group) {
        return group?.Title is { Length: > 0 } title ? $"«{title}»" : "elegido";
    }

    private static string Who(PairedOwnerInfo? owner) {
        if(owner == null) {
            return "sin nombre";
        }

        var name = string.IsNullOrWhiteSpace(owner.Name) ? owner.UserId : owner.Name;
        return owner.Username is { Length: > 0 } username ? $"{name} (@{username})" : name;
    }
}
