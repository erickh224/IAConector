using IAConector.Application.Services.Hosting;

namespace IAConector.Application.Modules.ChatCommands;

/// <summary>El texto de /ayuda, armado desde <see cref="BotCommandCatalog"/>: en General los comandos de una sesión piden su número.</summary>
public static class ChatCommandHelp {

    private static readonly HashSet<string> SessionCommands = new(StringComparer.Ordinal) {
        BotCommandCatalog.Si, BotCommandCatalog.No, BotCommandCatalog.Parar, BotCommandCatalog.Teclas, BotCommandCatalog.Pantalla,
        BotCommandCatalog.Ultimo, BotCommandCatalog.Skills, BotCommandCatalog.Limpiar, BotCommandCatalog.Resumir, BotCommandCatalog.Modo
    };

    private static readonly HashSet<string> AssistantCommands = new(StringComparer.Ordinal) {
        BotCommandCatalog.Estado, BotCommandCatalog.QuienSoy, BotCommandCatalog.Mcp, BotCommandCatalog.Agente, BotCommandCatalog.Version, BotCommandCatalog.Ayuda
    };

    public static string Build(bool inSessionTopic, bool isOwner = false) {
        return inSessionTopic ? ForTopic() : ForGeneral(isOwner);
    }

    private static string ForTopic() {
        var lines = new List<string> {
            "*En el tema de una sesión*",
            "Lo que escribas va al agente. Si respondes o citas un mensaje, se lo paso como contexto.",
            ""
        };
        lines.AddRange(BotCommandCatalog.All.Where(c => c.AppliesTo(true)).Select(BotCommandCatalog.HelpLine));
        lines.Add("");
        lines.Add("Cualquier otro /comando va al agente tal cual (/compact, /help, tus skills). Con // va al agente aunque yo tenga uno igual: //ayuda.");
        lines.Add("");
        lines.Add(AppVersion.Banner);
        return string.Join("\n", lines);
    }

    private static string ForGeneral(bool isOwner) {
        var general = BotCommandCatalog.All.Where(c => c.AppliesTo(false) && !c.OwnerOnly).ToList();
        var lines = new List<string> { "*Sesiones de Claude Code (herdr, solo owner)*" };
        lines.AddRange(general.Where(c => !AssistantCommands.Contains(c.Name)).Select(c => BotCommandCatalog.HelpLine(SessionCommands.Contains(c.Name) ? WithNumber(c) : c)));
        lines.Add("");
        lines.Add("*Asistente*");
        lines.AddRange(general.Where(c => AssistantCommands.Contains(c.Name)).Select(BotCommandCatalog.HelpLine));
        if(isOwner) {
            lines.Add("");
            lines.Add("*Acceso (solo owner)*");
            lines.AddRange(BotCommandCatalog.All.Where(c => c.OwnerOnly).Select(BotCommandCatalog.HelpLine));
            lines.Add("Cuando alguien nuevo escribe, te llega un aviso con botones para aprobarlo o bloquearlo.");
        }

        lines.Add("");
        lines.Add("En el tema de una sesión los comandos no llevan número y el resto de lo que escribas va al agente. Cualquier otro mensaje va al asistente.");
        lines.Add("");
        lines.Add(AppVersion.Banner);
        return string.Join("\n", lines);
    }

    private static BotCommand WithNumber(BotCommand command) {
        return command with { Usage = $"<número> {command.Usage}".TrimEnd() };
    }
}
