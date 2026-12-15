using IAConector.Abstractions.Herdr;
using IAConector.Application.Options;

namespace IAConector.Application.Modules.HerdrSessions;

public sealed class HerdrControllerIdentity {

    private const string _topicSeparator = " · ";

    private string _terminalId = string.Empty;
    private string _name = string.Empty;
    private volatile bool _active;

    public string TerminalId {
        get => Volatile.Read(ref _terminalId);
        set => Volatile.Write(ref _terminalId, value ?? string.Empty);
    }

    public string Name {
        get => Volatile.Read(ref _name);
        set => Volatile.Write(ref _name, value?.Trim() ?? string.Empty);
    }

    public bool Active {
        get => _active;
        set => _active = value;
    }

    public string NameOr(HerdrControllerOptions options) {
        var name = Name;
        return name.Length > 0 ? name : options.Name.Trim();
    }

    public bool Matches(HerdrAgent agent, string tabLabel, HerdrControllerOptions options) {
        if(!options.Enabled || !Active) {
            return false;
        }

        var terminal = TerminalId;
        var name = NameOr(options);
        return (terminal.Length > 0 && string.Equals(agent.TerminalId, terminal, StringComparison.Ordinal))
            || IsNamed(tabLabel, name)
            || IsNamed(agent.Name, name);
    }

    public bool OwnsTopic(string terminalId, string topicName, HerdrControllerOptions options) {
        if(!options.Enabled || !Active) {
            return false;
        }

        var terminal = TerminalId;
        if(terminal.Length > 0 && string.Equals(terminalId, terminal, StringComparison.Ordinal)) {
            return true;
        }

        var separator = topicName.LastIndexOf(_topicSeparator, StringComparison.Ordinal);
        var label = separator < 0 ? topicName : topicName[(separator + _topicSeparator.Length)..];
        return IsNamed(label, NameOr(options));
    }

    public static bool IsNamed(string? label, string name) {
        return !string.IsNullOrWhiteSpace(name) && string.Equals(label?.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase);
    }
}
