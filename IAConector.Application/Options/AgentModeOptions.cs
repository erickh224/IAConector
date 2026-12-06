namespace IAConector.Application.Options;

/// <summary>
/// "Modo agente": todo mensaje de una conversación con esto prendido se manda directo a Claude
/// Code local en vez de a la API rápida. La aprobación real es entrar al modo (Owner + botón);
/// una vez adentro no se re-pregunta por cada acción — para eso está <c>bypassPermissions</c> más
/// el sandbox de directorio propio de Claude Code (confinamiento real, verificado a mano).
/// </summary>
public sealed class AgentModeOptions {
    public const string SectionName = "AgentMode";

    /// <summary>Directorio de trabajo por defecto — el límite real de qué puede tocar Claude Code en este modo.</summary>
    public string DefaultWorkingDirectory { get; set; } = string.Empty;

    public string PermissionMode { get; set; } = "bypassPermissions";

    public int TimeoutSeconds { get; set; } = 1800;
}
