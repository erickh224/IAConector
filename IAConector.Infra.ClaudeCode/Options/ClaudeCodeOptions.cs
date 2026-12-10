namespace IAConector.Infra.ClaudeCode.Options;

public sealed class ClaudeCodeOptions {
    public const string SectionName = "ClaudeCode";

    /// <summary>Nombre o ruta del ejecutable. En Windows resuelve directo (es un .exe nativo, no un shim .cmd).</summary>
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
