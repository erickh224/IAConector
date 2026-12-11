namespace IAConector.Application.Options;

public sealed class HerdrSessionsOptions {
    public const string SectionName = "Herdr";

    public bool Enabled { get; set; }

    public string AllowedRootPath { get; set; } = string.Empty;

    public int DefaultReadLines { get; set; } = 40;

    public int MaxReadLines { get; set; } = 200;

    public int MaxReadChars { get; set; } = 3500;

    public int RadarReadLines { get; set; } = 60;

    public int RadarTailLines { get; set; } = 6;

    public int RadarTailChars { get; set; } = 500;

    /// <summary>
    /// Qué sesiones puede escribir el bot (delegar, cerrar, cambiar modo); la aprobación con botones se pide siempre.
    /// Names (por defecto): solo las de <see cref="WritableSessionNames"/>; con la lista vacía, ninguna. All: toda sesión
    /// con un agente Claude Code. Las sesiones que crea el bot y la sesión controlador son writable en ambos modos.
    /// </summary>
    public HerdrWritableMode WritableMode { get; set; } = HerdrWritableMode.Names;

    /// <summary>Nombres de pestaña o de agente writable cuando <see cref="WritableMode"/> es Names.</summary>
    public List<string> WritableSessionNames { get; set; } = [];

    /// <summary>Sesión de herdr, fuera del proceso del bot, que compila, prueba y reinicia IAConector. Vacío: no se indica ninguna.</summary>
    public string BotMaintenanceSessionName { get; set; } = "locator";

    public int DelegationPollSeconds { get; set; } = 3;

    public int DelegationStartGraceSeconds { get; set; } = 20;

    public int DelegationTimeoutMinutes { get; set; } = 120;

    public int DelegationReadLines { get; set; } = 200;

    public int DelegationReplyChars { get; set; } = 3000;

    public int PermissionModeStepMilliseconds { get; set; } = 700;

    /// <summary>Pausa tras cada tecla al responder una pregunta del agente (AskUserQuestion), antes de releer la pantalla.</summary>
    public int AskStepMilliseconds { get; set; } = 300;

    public string DelegationReplyHint { get; set; } = "Tu respuesta final se le reenvía al usuario por Telegram, en su teléfono: hazla breve y con viñetas; si usas una tabla, que tenga hasta 3 columnas y celdas concisas.";

    public bool ActivityNotificationsEnabled { get; set; } = true;

    /// <summary>Cada cuánto se revisa herdr para avisos, temas e íconos (mínimo 5).</summary>
    public int ActivityPollSeconds { get; set; } = 5;

    public List<string> ActivityIgnoredSessionNames { get; set; } = [];

    public int ActivityReplyChars { get; set; } = 700;

    /// <summary>
    /// En el tema de una sesión se reenvían desde su transcript los turnos que no pidió el chat (escritos en la terminal
    /// o que empezó el agente), enteros y con su pie. Con false, el aviso de fin sigue saliendo de la pantalla.
    /// </summary>
    public bool MirrorTerminalTurns { get; set; } = true;

    /// <summary>
    /// Segundos trabajando antes de dejar en el tema de la sesión un mensaje de avance (tiempo, pasos, último paso) que
    /// se edita cada minuto sin mandar otros; 0 lo apaga.
    /// </summary>
    public int ProgressAfterSeconds { get; set; } = 90;

    public bool AllowCreateSessions { get; set; }

    /// <summary>
    /// En el tema de una sesión, el texto va directo al agente (sin pasar por Claude ni pedir aprobación) y su
    /// respuesta vuelve al tema. Con false, el tema conversa con Claude como el General.
    /// </summary>
    public bool DirectTopicMessages { get; set; } = true;

    /// <summary>Carpeta de los transcripts de Claude Code; vacío: ~/.claude/projects.</summary>
    public string ClaudeProjectsPath { get; set; } = string.Empty;

    public string CreateSessionsWorkspaceId { get; set; } = string.Empty;

    public HerdrControllerOptions Controller { get; set; } = new();
}

public enum HerdrWritableMode {
    All,
    Names
}
