namespace IAConector.Application.Modules.HerdrSessions;

public enum AgentPermissionMode {
    Manual,
    AcceptEdits,
    Plan,
    Auto,
    Bypass
}

public static class AgentPermissionModeReader {

    private const int _footerLines = 6;

    private static readonly (string Marker, AgentPermissionMode Mode)[] _markers = [
        ("auto mode on", AgentPermissionMode.Auto),
        ("accept edits on", AgentPermissionMode.AcceptEdits),
        ("plan mode on", AgentPermissionMode.Plan),
        ("bypass permissions on", AgentPermissionMode.Bypass)
    ];

    public static AgentPermissionMode Detect(string screen) {
        var footer = (screen ?? string.Empty)
            .ReplaceLineEndings("\n")
            .Split('\n')
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .TakeLast(_footerLines);

        foreach(var line in footer) {
            foreach(var (marker, mode) in _markers) {
                if(line.Contains(marker, StringComparison.OrdinalIgnoreCase)) {
                    return mode;
                }
            }
        }

        return AgentPermissionMode.Manual;
    }

    public static bool TryParse(string? value, out AgentPermissionMode mode) {
        switch(value?.Trim().ToLowerInvariant()) {
            case "auto" or "automatico" or "automático":
                mode = AgentPermissionMode.Auto;
                return true;
            case "manual" or "normal" or "default":
                mode = AgentPermissionMode.Manual;
                return true;
            default:
                mode = AgentPermissionMode.Manual;
                return false;
        }
    }

    public static string Label(AgentPermissionMode mode) {
        return mode switch {
            AgentPermissionMode.Auto => "automático",
            AgentPermissionMode.AcceptEdits => "aceptar ediciones",
            AgentPermissionMode.Plan => "plan",
            AgentPermissionMode.Bypass => "sin permisos (bypass)",
            _ => "manual"
        };
    }
}
