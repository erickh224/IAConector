namespace IAConector.Application.Options;

public sealed class BotInstanceOptions {
    public const string SectionName = "Bot";

    /// <summary>
    /// Un solo proceso del bot a la vez: dos haciendo polling con el mismo token se pisan (409) y duplican avisos.
    /// Si el candado ya está tomado, el proceso sale con código 3 sin arrancar nada. False lo apaga.
    /// </summary>
    public bool SingleInstance { get; set; } = true;

    /// <summary>Archivo del candado; vacío: iaconector.lock en la carpeta local de IAConector (%LOCALAPPDATA%\IAConector en Windows, ~/Library/Application Support/IAConector en macOS, ~/.local/share/IAConector en Linux). Una ruta relativa se toma desde esa carpeta.</summary>
    public string InstanceLockPath { get; set; } = string.Empty;
}
