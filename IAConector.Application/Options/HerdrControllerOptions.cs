using System.Text.RegularExpressions;

namespace IAConector.Application.Options;

/// <summary>
/// Herdr:Controller: una pestaña de herdr con Claude Code que el bot mantiene abierta para hablarle desde Telegram sin
/// comandos. Si falta (reinicio del PC, pestaña cerrada), la vuelve a abrir. Es independiente de AllowCreateSessions y
/// siempre es writable, aun con WritableMode Names.
/// </summary>
public sealed partial class HerdrControllerOptions {

    public bool Enabled { get; set; }

    /// <summary>Nombre de la pestaña y del agente; la sesión se reconoce por él (sin distinguir mayúsculas).</summary>
    public string Name { get; set; } = "controlador";

    /// <summary>Carpeta donde arranca Claude, completa o relativa a Herdr:AllowedRootPath, y siempre dentro de ella; vacío: la raíz.</summary>
    public string Folder { get; set; } = string.Empty;

    /// <summary>Workspace de herdr donde se abre; vacío: el de la sesión enfocada o la de actividad más reciente, como /nuevo.</summary>
    public string WorkspaceId { get; set; } = string.Empty;

    /// <summary>Cada cuánto se revisa que siga abierta (mínimo 15). Tras un fallo la espera se duplica, hasta 30 min.</summary>
    public int CheckIntervalSeconds { get; set; } = 60;

    /// <summary>De 1 a 30 letras, números, espacios, _ o -: así se puede pasar tal cual a herdr como nombre de pestaña y de agente.</summary>
    public static bool IsValidName(string? name) {
        return name != null && NamePattern().IsMatch(name.Trim());
    }

    [GeneratedRegex(@"^[\p{L}\p{Nd} _-]{1,30}$")]
    private static partial Regex NamePattern();
}
