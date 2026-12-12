namespace IAConector.Infra.ClaudeCode.Options;

public sealed class ClaudeCodeOptions {
    public const string SectionName = "ClaudeCode";

    /// <summary>
    /// Nombre (se busca en el PATH) o ruta completa del ejecutable. En Windows resuelve directo (es un .exe nativo, no un
    /// shim .cmd). Con arranque automático en macOS o Linux conviene la ruta completa: launchd y systemd no cargan el PATH
    /// de tu shell. <c>IAConector setup</c> la escribe sola si encuentra claude.
    /// </summary>
    public string ExecutablePath { get; set; } = "claude";

    /// <summary>
    /// Corre headless (-p): lo que pida aprobación se niega, porque nadie puede darla. En "auto" el
    /// clasificador de Claude Code aprueba lo rutinario y frena lo riesgoso, sin preguntar.
    /// </summary>
    public string PermissionMode { get; set; } = "auto";

    /// <summary>Vocabulario de tools DE CLAUDE CODE (Read/Edit/Bash/...), no tiene nada que ver con las tools de IAConector.</summary>
    public List<string> DefaultAllowedTools { get; set; } = ["Read", "Edit", "Write", "Glob", "Grep", "Bash", "PowerShell", "WebFetch", "WebSearch"];

    public int DefaultTimeoutSeconds { get; set; } = 1800;
}
