using IAConector.Abstractions.Herdr;
using IAConector.Application.Options;

namespace IAConector.Application.Modules.HerdrSessions;

public sealed class HerdrControllerIdentity {

    private string _terminalId = string.Empty;
    private volatile bool _active;

    public string TerminalId {
        get => Volatile.Read(ref _terminalId);
        set => Volatile.Write(ref _terminalId, value ?? string.Empty);
    }

    public bool Active {
        get => _active;
        set => _active = value;
    }

    public bool Matches(HerdrAgent agent, string tabLabel, HerdrControllerOptions options) {
        if(!options.Enabled || !Active) {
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
