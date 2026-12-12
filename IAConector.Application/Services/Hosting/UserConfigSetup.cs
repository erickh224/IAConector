using System.Globalization;
using System.Text.Json.Nodes;

namespace IAConector.Application.Services.Hosting;

public sealed record UserConfigSetupAnswers(
    string BotToken,
    string BotUsername,
    long OwnerUserId,
    string? OwnerName,
    long? ForumChatId,
    string AllowedRootPath,
    IReadOnlyList<string>? WritableSessionNames,
    string? HerdrExecutablePath,
    string? ClaudeExecutablePath,
    string? AnthropicApiKey,
    bool KeepWritableSessions = false,
    string? AssistantName = null);

public sealed record UserConfigWritableSessions(bool All, IReadOnlyList<string> Names);

public static class UserConfigSetup {

    private const string _telegramChannel = "Telegram";

    public static JsonObject Apply(JsonObject config, UserConfigSetupAnswers answers) {
        var telegram = Section(config, "Telegram");
        telegram["Enabled"] = true;
        telegram["BotToken"] = answers.BotToken;
        telegram["BotUsername"] = answers.BotUsername;
        telegram["Mode"] = answers.ForumChatId.HasValue ? "Forum" : "Private";
        telegram["ForumChatId"] = answers.ForumChatId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

        ApplyOwner(Section(config, "ChatAccess"), answers);

        var herdr = Section(config, "Herdr");
        herdr["Enabled"] = true;
        herdr["AllowedRootPath"] = answers.AllowedRootPath;
        if(!answers.KeepWritableSessions || SavedWritableSessions(config) == null) {
            herdr["WritableMode"] = answers.WritableSessionNames == null ? "All" : "Names";
            herdr["WritableSessionNames"] = new JsonArray((answers.WritableSessionNames ?? []).Select(name => (JsonNode?)JsonValue.Create(name)).ToArray());
        }
        if(!string.IsNullOrWhiteSpace(answers.HerdrExecutablePath)) {
            herdr["ExecutablePath"] = answers.HerdrExecutablePath;
        }

        var controller = Section(herdr, "Controller");
        controller["Enabled"] = answers.AssistantName != null;
        if(answers.AssistantName != null) {
            controller["Name"] = answers.AssistantName.Trim();
        }

        if(!string.IsNullOrWhiteSpace(answers.ClaudeExecutablePath)) {
            Section(config, "ClaudeCode")["ExecutablePath"] = answers.ClaudeExecutablePath;
        }

        if(!string.IsNullOrWhiteSpace(answers.AnthropicApiKey)) {
            Section(config, "Anthropic")["ApiKey"] = answers.AnthropicApiKey;
        }

        return config;
    }

    public static string? SavedValue(JsonObject config, string section, string key) {
        return config[section] is JsonObject values && Text(values[key]) is { } text && !string.IsNullOrWhiteSpace(text) ? text : null;
    }

    public static string? SavedAssistantName(JsonObject config) {
        if(config["Herdr"] is not JsonObject herdr || herdr["Controller"] is not JsonObject controller) {
            return null;
        }

        var enabled = controller["Enabled"] is JsonValue value && value.TryGetValue<bool>(out var on) && on;
        return enabled ? Text(controller["Name"]) ?? "controlador" : null;
    }

    public static UserConfigWritableSessions? SavedWritableSessions(JsonObject config) {
        if(config["Herdr"] is not JsonObject herdr || Text(herdr["WritableMode"]) is not { } mode || string.IsNullOrWhiteSpace(mode)) {
            return null;
        }

        if(string.Equals(mode.Trim(), "All", StringComparison.OrdinalIgnoreCase)) {
            return new UserConfigWritableSessions(true, []);
        }

        var names = herdr["WritableSessionNames"] is JsonArray array
            ? array.Select(Text).Where(name => !string.IsNullOrWhiteSpace(name)).Select(name => name!).ToList()
            : [];
        return new UserConfigWritableSessions(false, names);
    }

    private static void ApplyOwner(JsonObject chatAccess, UserConfigSetupAnswers answers) {
        var ownerId = answers.OwnerUserId.ToString(CultureInfo.InvariantCulture);
        if(chatAccess["Owners"] is not JsonArray owners) {
            owners = new JsonArray();
            chatAccess["Owners"] = owners;
        }

        var existing = owners.OfType<JsonObject>().FirstOrDefault(owner =>
            string.Equals(Text(owner["Channel"]), _telegramChannel, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Text(owner["ExternalUserId"]), ownerId, StringComparison.Ordinal));
        if(existing == null) {
            existing = new JsonObject { ["Channel"] = _telegramChannel, ["ExternalUserId"] = ownerId };
            owners.Add(existing);
        }

        if(!string.IsNullOrWhiteSpace(answers.OwnerName)) {
            existing["DisplayName"] = answers.OwnerName;
        }
    }

    private static string? Text(JsonNode? node) {
        if(node is not JsonValue value) {
            return null;
        }

        if(value.TryGetValue<string>(out var text)) {
            return text;
        }

        return value.TryGetValue<long>(out var number) ? number.ToString(CultureInfo.InvariantCulture) : null;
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
