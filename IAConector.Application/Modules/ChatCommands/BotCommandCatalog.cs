namespace IAConector.Application.Modules.ChatCommands;

[Flags]
public enum BotCommandPlace {
    General = 1,
    Topic = 2,
    Both = General | Topic
}

public sealed record BotCommand(string Name, string Usage, string Description, BotCommandPlace Place, params string[] Aliases) {
    public bool OwnerOnly { get; init; }

    public bool AppliesTo(bool inSessionTopic) {
        return Place.HasFlag(inSessionTopic ? BotCommandPlace.Topic : BotCommandPlace.General);
    }
}

public static class BotCommandCatalog {

    public const string Nuevo = "nuevo";
    public const string Estado = "estado";
    public const string Ayuda = "ayuda";
    public const string QuienSoy = "quiensoy";
    public const string Mcp = "mcp";
    public const string Agente = "agente";
    public const string Sesiones = "sesiones";
    public const string Agentes = "agentes";
    public const string Leer = "leer";
    public const string Modo = "modo";
    public const string Si = "si";
    public const string No = "no";
    public const string Parar = "parar";
    public const string Teclas = "k";
    public const string Pantalla = "pantalla";
    public const string Ultimo = "ultimo";
    public const string Skills = "skills";
    public const string Limpiar = "limpiar";
    public const string Resumir = "resumir";
    public const string Monitor = "monitor";
    public const string Acceso = "acceso";
    public const string Version = "version";

    public static readonly IReadOnlyList<BotCommand> All = [
        new(Nuevo, "[carpeta] [nombre]", "Sin nada, conversación nueva. Con carpeta, abre una sesión de Claude Code con su tema. En un tema, igual que /limpiar", BotCommandPlace.Both),
        new(Agentes, "", "Las sesiones con un botón a su tema; primero las que esperan permiso", BotCommandPlace.Both),
        new(Sesiones, "", "Las sesiones de herdr numeradas, con su estado", BotCommandPlace.Both),
        new(Leer, "<número> [líneas]", "La pantalla de una sesión, sin escribirle", BotCommandPlace.Both),
        new(Si, "", "Responde que sí al permiso en pantalla", BotCommandPlace.Both, "sí", "yes"),
        new(No, "", "Responde que no al permiso en pantalla", BotCommandPlace.Both),
        new(Parar, "", "Manda Esc: corta lo que esté haciendo el agente", BotCommandPlace.Both, "stop"),
        new(Teclas, "<teclas>", "Teclas sueltas: enter, esc, tab, shift+tab, flechas, ctrl+c, space, 1 a 9", BotCommandPlace.Both),
        new(Pantalla, "", "La pantalla actual de la sesión", BotCommandPlace.Both),
        new(Ultimo, "", "Vuelve a mandar la última respuesta completa del agente", BotCommandPlace.Both, "último"),
        new(Skills, "[filtro]", "Las skills de Claude Code, con un botón para mandar cada una", BotCommandPlace.Both),
        new(Limpiar, "", "Manda /clear al agente (te pide confirmación)", BotCommandPlace.Both),
        new(Resumir, "", "Manda /compact al agente para resumir su contexto", BotCommandPlace.Both),
        new(Monitor, "[10-200 | avance on|off]", "En este tema: cuántas líneas muestran /pantalla y /leer, y si llega el avance cada minuto mientras la sesión trabaja", BotCommandPlace.Topic),
        new(Modo, "[auto|manual]", "Ve o cambia el modo de permisos de la sesión", BotCommandPlace.Both),
        new(Estado, "", "Mensajes y tokens de la conversación con el asistente", BotCommandPlace.General),
        new(QuienSoy, "", "Tu identidad y rol", BotCommandPlace.Both),
        new(Mcp, "", "Los servers MCP remotos y si están prendidos", BotCommandPlace.General),
        new(Agente, "[on|off]", "Modo agente: Claude Code local procesa cada mensaje", BotCommandPlace.General),
        new(Acceso, "[pendientes]", "Quién usa el bot: aprueba, cambia el rol o bloquea (en tu chat privado)", BotCommandPlace.General) { OwnerOnly = true },
        new(Version, "", "La versión de IAConector que está corriendo", BotCommandPlace.General, "versión"),
        new(Ayuda, "", "Esta ayuda", BotCommandPlace.Both, "help", "start")
    ];

    private static readonly HashSet<string> _agentNamesInTopic = new(StringComparer.Ordinal) { "help", "start" };

    public static BotCommand? Find(string name, bool inSessionTopic) {
        if(inSessionTopic && _agentNamesInTopic.Contains(name)) {
            return null;
        }

        var command = All.FirstOrDefault(c => c.Name == name || c.Aliases.Contains(name));
        return command != null && command.AppliesTo(inSessionTopic) ? command : null;
    }

    public static IReadOnlyList<(string Command, string Description)> ForumMenu() {
        return Menu(BotCommandPlace.Topic);
    }

    public static IReadOnlyList<(string Command, string Description)> Menu(BotCommandPlace place, bool forOwner = false) {
        return All.Where(c => (c.Place & place) != 0 && (forOwner || !c.OwnerOnly))
            .Select(c => (c.Name, c.Description.Length <= 256 ? c.Description : c.Description[..255] + "…"))
            .ToList();
    }

    public static string HelpLine(BotCommand command) {
        var usage = command.Usage.Length > 0 ? $" {command.Usage}" : string.Empty;
        return $"/{command.Name}{usage} — {command.Description}";
    }
}
