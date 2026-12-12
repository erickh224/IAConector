using System.Text.Json.Nodes;
using IAConector.Application.Options;

namespace IAConector.Application.Services.Hosting;

public sealed record SetupFolderChoice(string? Path, string? Problem) {
    public bool Ok => Problem == null;
}

public sealed record SetupWritableChoice(bool Keep, IReadOnlyList<string>? Names);

public sealed record SetupAssistantChoice(string? Name, string? Problem) {
    public bool Ok => Problem == null;
}

public sealed record SetupTool(string Name, string? Path, string Summary) {
    public bool Found => Path != null;
}

public static class UserConfigSetupInput {

    public const string ToolsMissingNote = "Puedes seguir: el setup guarda la configuración igual y el bot los usa cuando estén en el PATH.";

    public const string DefaultAssistantName = "controlador";

    public const string NoneWord = "-";

    public const string AllWord = "*";

    public const string InvalidAssistantNameMessage = "Usa de 1 a 30 letras, números, espacios, _ o -.";

    public static IReadOnlyList<SetupTool> LocateTools() {
        return [
            LocateTool("herdr", "Instálalo desde https://herdr.dev: sin herdr el bot no ve tus sesiones."),
            LocateTool("claude", "Instala Claude Code e inicia sesión con «claude»: las sesiones de herdr lo necesitan.")
        ];
    }

    public static SetupTool LocateTool(string name, string missingHint) {
        var path = ExecutableLocator.Find(name);
        if(path == null) {
            return new SetupTool(name, null, $"{name}: no lo encontré en el PATH. {missingHint}");
        }

        if(OperatingSystem.IsWindows() && ExecutableLocator.IsWindowsScriptShim(path)) {
            return new SetupTool(name, null, $"{name}: {path} es un script .cmd y IAConector necesita el ejecutable. Instala la versión nativa.");
        }

        return new SetupTool(name, path, $"{name}: {path}");
    }

    public static string SuggestedAllowedRoot(JsonObject config) {
        var saved = UserConfigSetup.SavedValue(config, "Herdr", "AllowedRootPath");
        return !string.IsNullOrWhiteSpace(saved) ? saved : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    public static SetupFolderChoice ChooseAllowedRoot(string? typed, string suggested) {
        var text = (typed ?? string.Empty).Trim().Trim('"');
        var path = ExpandHome(text.Length == 0 ? suggested : text);
        return Directory.Exists(path)
            ? new SetupFolderChoice(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)), null)
            : new SetupFolderChoice(null, $"No existe la carpeta {path}.");
    }

    public static SetupWritableChoice ChooseWritableSessions(string? typed, UserConfigWritableSessions? saved) {
        var text = (typed ?? string.Empty).Trim();
        if(saved != null && text.Length == 0) {
            return new SetupWritableChoice(true, null);
        }

        if(text == AllWord) {
            return new SetupWritableChoice(false, null);
        }

        if(text == NoneWord) {
            return new SetupWritableChoice(false, []);
        }

        return new SetupWritableChoice(false, text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
    }

    public static string DescribeWritableSessions(UserConfigWritableSessions sessions) {
        if(sessions.All) {
            return "todas";
        }

        return sessions.Names.Count == 0 ? "ninguna" : string.Join(", ", sessions.Names);
    }

    public static string SuggestedAssistantName(JsonObject config) {
        return UserConfigSetup.SavedAssistantName(config) ?? DefaultAssistantName;
    }

    public static SetupAssistantChoice ChooseAssistantName(string? typed, string suggested) {
        var text = (typed ?? string.Empty).Trim();
        if(text == NoneWord) {
            return new SetupAssistantChoice(null, null);
        }

        var name = text.Length == 0 ? suggested : text;
        return HerdrControllerOptions.IsValidName(name)
            ? new SetupAssistantChoice(name, null)
            : new SetupAssistantChoice(null, InvalidAssistantNameMessage);
    }

    public static string? ChooseAnthropicKey(string? typed) {
        var text = (typed ?? string.Empty).Trim();
        return text.Length == 0 ? null : text;
    }

    public static string ExpandHome(string path) {
        if(path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal)) {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path.Length > 2 ? path[2..] : string.Empty);
        }

        return Environment.ExpandEnvironmentVariables(path);
    }
}
