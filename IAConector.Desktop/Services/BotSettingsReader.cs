using IAConector.Application.Services.Hosting;
using Microsoft.Extensions.Configuration;

namespace IAConector.Desktop.Services;

public sealed record BotSettingsOverview(
    string ConfigPath,
    bool HasBotToken,
    string? BotUsername,
    IReadOnlyList<string> Owners,
    string? ForumChatId,
    string? WorkspaceFolder,
    UserConfigWritableSessions? WritableSessions,
    string? AssistantName,
    bool HasAnthropicKey,
    bool PrivateChatOnly = false) {

    public static BotSettingsOverview Empty(string configPath) {
        return new BotSettingsOverview(configPath, false, null, [], null, null, null, null, false);
    }

    public bool HasOwners => Owners.Count > 0;

    public bool HasForumGroup => !string.IsNullOrWhiteSpace(ForumChatId);

    public bool GroupSettled => HasForumGroup || PrivateChatOnly;

    public bool HasWorkspace => !string.IsNullOrWhiteSpace(WorkspaceFolder);

    public bool IsComplete => HasBotToken && HasOwners && GroupSettled && HasWorkspace;

    public string GroupText => HasForumGroup ? "Grupo con temas vinculado" : PrivateChatOnly ? "Solo el chat privado" : "Sin grupo";

    public IReadOnlyList<string> MissingParts {
        get {
            var missing = new List<string>();
            if(!HasBotToken) {
                missing.Add("el bot");
            }

            if(!HasOwners) {
                missing.Add("tu usuario como dueño");
            }

            if(!GroupSettled) {
                missing.Add("el grupo con temas");
            }

            if(!HasWorkspace) {
                missing.Add("la carpeta de trabajo");
            }

            return missing;
        }
    }
}

public interface IBotSettingsReader {
    BotSettingsOverview Read();
}

internal sealed class BotSettingsReader : IBotSettingsReader {

    private readonly string _contentRoot;

    public BotSettingsReader(string contentRoot) {
        _contentRoot = contentRoot;
    }

    public BotSettingsOverview Read() {
        var path = UserConfigFile.ResolvePath();
        IConfiguration configuration;
        try {
            configuration = ClientConfiguration.Load(path, _contentRoot);
        } catch(Exception ex) when(ex is InvalidDataException or IOException or FormatException or UnauthorizedAccessException) {
            return BotSettingsOverview.Empty(path);
        }

        return FromConfiguration(path, configuration);
    }

    internal static BotSettingsOverview FromConfiguration(string configPath, IConfiguration configuration) {
        var controllerOn = bool.TryParse(configuration["Herdr:Controller:Enabled"], out var on) && on;
        var assistant = controllerOn ? Value(configuration, "Herdr:Controller:Name") ?? UserConfigSetupInput.DefaultAssistantName : null;
        var forumChatId = Value(configuration, "Telegram:ForumChatId");
        return new BotSettingsOverview(
            configPath,
            Value(configuration, "Telegram:BotToken") != null,
            Value(configuration, "Telegram:BotUsername")?.TrimStart('@'),
            Owners(configuration),
            forumChatId,
            Value(configuration, "Herdr:AllowedRootPath"),
            WritableSessions(configuration),
            assistant,
            Value(configuration, "Anthropic:ApiKey") != null,
            forumChatId == null && string.Equals(Value(configuration, "Telegram:Mode"), "Private", StringComparison.OrdinalIgnoreCase));
    }

    private static List<string> Owners(IConfiguration configuration) {
        return configuration.GetSection("ChatAccess:Owners").GetChildren()
            .Select(owner => Value(owner, "DisplayName") ?? Value(owner, "ExternalUserId"))
            .Where(name => name != null)
            .Select(name => name!)
            .ToList();
    }

    private static UserConfigWritableSessions? WritableSessions(IConfiguration configuration) {
        if(Value(configuration, "Herdr:WritableMode") is not { } mode) {
            return null;
        }

        if(string.Equals(mode, "All", StringComparison.OrdinalIgnoreCase)) {
            return new UserConfigWritableSessions(true, []);
        }

        var names = configuration.GetSection("Herdr:WritableSessionNames").GetChildren()
            .Select(child => child.Value?.Trim())
            .Where(name => !string.IsNullOrEmpty(name))
            .Select(name => name!)
            .ToList();
        return new UserConfigWritableSessions(false, names);
    }

    private static string? Value(IConfiguration configuration, string key) {
        return configuration[key] is { } text && !string.IsNullOrWhiteSpace(text) ? text.Trim() : null;
    }
}
