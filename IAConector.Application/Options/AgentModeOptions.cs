namespace IAConector.Application.Options;

/// <summary>
/// "Modo agente": todo mensaje de una conversación con esto prendido se manda directo a Claude
/// Code local en vez de a la API rápida. La aprobación real es entrar al modo (Owner + botón);
/// una vez adentro no se re-pregunta por cada acción: el modo <c>auto</c> de Claude Code deja pasar
/// lo rutinario y frena lo riesgoso, dentro del sandbox de directorio de Claude Code.
/// </summary>
public sealed class AgentModeOptions {
    public const string SectionName = "AgentMode";

    /// <summary>Directorio de trabajo por defecto — el límite real de qué puede tocar Claude Code en este modo.</summary>
    public string DefaultWorkingDirectory { get; set; } = string.Empty;

    public string PermissionMode { get; set; } = "auto";

    public int TimeoutSeconds { get; set; } = 1800;
}
