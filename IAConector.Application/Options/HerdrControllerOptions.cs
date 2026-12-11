namespace IAConector.Application.Options;

/// <summary>
/// Herdr:Controller: una pestaña de herdr con Claude Code que el bot mantiene abierta para hablarle desde Telegram sin
/// comandos. Si falta (reinicio del PC, pestaña cerrada), la vuelve a abrir. Es independiente de AllowCreateSessions y
/// siempre es writable, aun con WritableMode Names.
/// </summary>
public sealed class HerdrControllerOptions {

    public bool Enabled { get; set; }

    /// <summary>Nombre de la pestaña y del agente; la sesión se reconoce por él (sin distinguir mayúsculas).</summary>
    public string Name { get; set; } = "controlador";

    /// <summary>Carpeta donde arranca Claude, completa o relativa a Herdr:AllowedRootPath, y siempre dentro de ella; vacío: la raíz.</summary>
    public string Folder { get; set; } = string.Empty;

    /// <summary>Workspace de herdr donde se abre; vacío: el de la sesión enfocada o la de actividad más reciente, como /nuevo.</summary>
    public string WorkspaceId { get; set; } = string.Empty;

    /// <summary>Cada cuánto se revisa que siga abierta (mínimo 15). Tras un fallo la espera se duplica, hasta 30 min.</summary>
    public int CheckIntervalSeconds { get; set; } = 60;
}
