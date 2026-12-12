using System.Text.Json.Nodes;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;

namespace IAConector.Desktop.Services;

public sealed record SetupProgress(
    string? LoadProblem,
    bool HasBotToken,
    string? BotUsername,
    IReadOnlyList<string> Owners,
    bool HasGroup,
    bool PrivateChatOnly,
    bool HasWorkspace,
    string? AssistantName,
    UserConfigWritableSessions? WritableSessions,
    bool HasAnthropicKey) {

    public static readonly SetupProgress Empty = new(null, false, null, [], false, false, false, null, null, false);

    public bool HasOwners => Owners.Count > 0;

    public bool GroupSettled => HasGroup || PrivateChatOnly;

    public bool IsComplete => HasBotToken && HasOwners && GroupSettled && HasWorkspace;
}

public sealed record WorkspaceForm(string Folder, string? AssistantName, string WritableSessions, string? AnthropicKey);

public interface ISetupProgressStore {
    SetupProgress Read();

    SetupSaveResult SaveWorkspace(WorkspaceForm form);

    SetupSaveResult UsePrivateChatOnly();
}

internal sealed class SetupProgressStore : ISetupProgressStore {

    private readonly Func<string> _configPath;
    private readonly Func<IReadOnlyList<SetupTool>> _locateTools;

    public SetupProgressStore() : this(UserConfigFile.ResolvePath, UserConfigSetupInput.LocateTools) {
    }

    internal SetupProgressStore(Func<string> configPath, Func<IReadOnlyList<SetupTool>> locateTools) {
        _configPath = configPath;
        _locateTools = locateTools;
    }

    public SetupProgress Read() {
        JsonObject config;
        try {
            config = UserConfigFile.Load(_configPath());
        } catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException) {
            return SetupProgress.Empty with { LoadProblem = $"No pude leer la configuración actual: {ex.Message}" };
        }

        var hasGroup = UserConfigSetup.SavedValue(config, "Telegram", "ForumChatId") != null;
        var mode = UserConfigSetup.SavedValue(config, "Telegram", "Mode");
        return new SetupProgress(
            null,
            UserConfigSetup.SavedValue(config, "Telegram", "BotToken") != null,
            UserConfigSetup.SavedValue(config, "Telegram", "BotUsername"),
            Owners(config),
            hasGroup,
            !hasGroup && string.Equals(mode, "Private", StringComparison.OrdinalIgnoreCase),
            UserConfigSetup.SavedValue(config, "Herdr", "AllowedRootPath") != null,
            UserConfigSetup.SavedAssistantName(config),
            UserConfigSetup.SavedWritableSessions(config),
            UserConfigSetup.SavedValue(config, "Anthropic", "ApiKey") != null);
    }

    public SetupSaveResult SaveWorkspace(WorkspaceForm form) {
        return Change(config => {
            var folder = UserConfigSetupInput.ChooseAllowedRoot(form.Folder, UserConfigSetupInput.SuggestedAllowedRoot(config));
            if(folder.Path is not { } allowedRoot) {
                return folder.Problem;
            }

            var assistant = form.AssistantName?.Trim();
            if(assistant != null && !HerdrControllerOptions.IsValidName(assistant)) {
                return UserConfigSetupInput.InvalidAssistantNameMessage;
            }

            var writable = UserConfigSetupInput.ChooseWritableSessions(form.WritableSessions, UserConfigSetup.SavedWritableSessions(config));
            var tools = _locateTools();
            UserConfigSetup.ApplyWorkspace(config, new UserConfigWorkspace(
                allowedRoot,
                writable.Names,
                tools.FirstOrDefault(t => t.Name == "herdr")?.Path,
                tools.FirstOrDefault(t => t.Name == "claude")?.Path,
                writable.Keep,
                assistant));
            if(UserConfigSetupInput.ChooseAnthropicKey(form.AnthropicKey) is { } key) {
                Section(config, "Anthropic")["ApiKey"] = key;
            }

            return null;
        });
    }

    public SetupSaveResult UsePrivateChatOnly() {
        return Change(config => {
            UserConfigSetup.ApplyForumGroup(config, null);
            return null;
        });
    }

    private SetupSaveResult Change(Func<JsonObject, string?> change) {
        var path = _configPath();
        try {
            var config = UserConfigFile.Load(path);
            if(change(config) is { } problem) {
                return new SetupSaveResult(false, problem);
            }

            UserConfigFile.Save(path, config);
            return new SetupSaveResult(true, null);
        } catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException) {
            return new SetupSaveResult(false, $"No pude guardar la configuración: {ex.Message}");
        }
    }

    private static IReadOnlyList<string> Owners(JsonObject config) {
        var owners = config["ChatAccess"] is JsonObject access && access["Owners"] is JsonArray list ? list.OfType<JsonObject>() : [];
        return owners
            .Select(owner => Text(owner["DisplayName"]) ?? Text(owner["ExternalUserId"]))
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Select(name => name!)
            .ToList();
    }

    private static string? Text(JsonNode? node) {
        return node switch {
            JsonValue value when value.TryGetValue<string>(out var text) => text,
            JsonValue value when value.TryGetValue<long>(out var number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => null
        };
    }

    private static JsonObject Section(JsonObject config, string name) {
        if(config[name] is JsonObject section) {
            return section;
        }

        section = new JsonObject();
        config[name] = section;
        return section;
    }
}
