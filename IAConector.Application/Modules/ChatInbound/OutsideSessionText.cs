namespace IAConector.Application.Modules.ChatInbound;

internal static class OutsideSessionText {

    private const string _noSession = "ℹ️ Aquí no hay una sesión de Claude Code, así que no hago nada con lo que escribas.";

    public static string For(bool isOwner, bool herdrEnabled) {
        if(!isOwner) {
            return "ℹ️ Fuera del tema de una sesión solo respondo comandos. Escribe /ayuda para ver cuáles.";
        }

        return herdrEnabled
            ? $"{_noSession} Escribe en el tema de una sesión o abre una con /nuevo <carpeta>. /agentes muestra las sesiones y /ayuda, todo lo que puedo hacer."
            : $"{_noSession} La integración con herdr está apagada (Herdr:Enabled). /ayuda muestra lo que puedo hacer.";
    }

    public static string ControllerNotOpened(string name, string? problem) {
        var reason = string.IsNullOrWhiteSpace(problem) ? string.Empty : $" ({problem.Trim().TrimEnd('.')})";
        return $"⚠️ No pude abrir «{name}»{reason}, así que tu mensaje no le llegó. Vuelve a enviarlo en un rato: yo sigo intentando abrirla.";
    }

    public static string ControllerUnavailable(string name) {
        return $"ℹ️ La sesión controlador «{name}» no está disponible ahora, así que no le entregué tu mensaje. Revisa que esté abierta en herdr (o el log del bot) y vuelve a escribir, o escribe en el tema de una sesión. /agentes muestra las sesiones y /ayuda, todo lo que puedo hacer.";
    }
}