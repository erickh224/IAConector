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
}