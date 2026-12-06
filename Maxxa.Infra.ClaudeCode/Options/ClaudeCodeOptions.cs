namespace Maxxa.Infra.ClaudeCode.Options;

public sealed class ClaudeCodeOptions {
    public const string SectionName = "ClaudeCode";

    /// <summary>Nombre o ruta del ejecutable. En Windows resuelve directo (es un .exe nativo, no un shim .cmd).</summary>
    public string ExecutablePath { get; set; } = "claude";

    /// <summary>
    /// "acceptEdits" (recomendado): auto-aprueba edición de archivos y filesystem básico; el resto
    /// (red, comandos no cubiertos por AllowedTools) sigue necesitando permiso explícito — pero como
    /// esto corre headless (-p), cualquier cosa que SÍ pida permiso interactivo se cuelga para siempre.
    /// Por eso la allowlist de AllowedTools es la que realmente decide qué puede hacer, no este modo.
    /// </summary>
    public string PermissionMode { get; set; } = "acceptEdits";

    /// <summary>Vocabulario de tools DE CLAUDE CODE (Read/Edit/Bash/...), no tiene nada que ver con las tools de IAConector.</summary>
    public List<string> DefaultAllowedTools { get; set; } = ["Read", "Edit", "Bash(git *)", "Bash(dotnet build*)", "Bash(dotnet test*)"];

    public int DefaultTimeoutSeconds { get; set; } = 1800;
}
