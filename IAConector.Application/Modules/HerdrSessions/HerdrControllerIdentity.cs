using IAConector.Abstractions.Herdr;
using IAConector.Application.Options;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Reconoce la sesión controlador (Herdr:Controller) por el nombre de su pestaña o de su agente y, desde que el bot la
/// ve, por su terminal: herdr recicla los pane_id, así que el pane nunca la identifica.
/// </summary>
public sealed class HerdrControllerIdentity {

    private string _terminalId = string.Empty;

    public string TerminalId {
        get => Volatile.Read(ref _terminalId);
        set => Volatile.Write(ref _terminalId, value ?? string.Empty);
    }

    public bool Matches(HerdrAgent agent, string tabLabel, HerdrControllerOptions options) {
        if(!options.Enabled) {
            return false;
        }

        var terminal = TerminalId;
        return (terminal.Length > 0 && string.Equals(agent.TerminalId, terminal, StringComparison.Ordinal))
            || IsNamed(tabLabel, options.Name)
            || IsNamed(agent.Name, options.Name);
    }

    public static bool IsNamed(string? label, string name) {
        return !string.IsNullOrWhiteSpace(name) && string.Equals(label?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
