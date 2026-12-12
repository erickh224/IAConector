using System.Globalization;
using System.Text.Json.Nodes;

namespace IAConector.Application.Services.Hosting;

/// <summary>
/// Lo que responde la persona en <c>IAConector setup</c>. <see cref="ForumChatId"/> null: solo chat privado.
/// <see cref="WritableSessionNames"/> null: el bot puede escribir en todas las sesiones; vacía: en ninguna.
/// <see cref="KeepWritableSessions"/>: deja las sesiones writable que ya estaban guardadas e ignora <see cref="WritableSessionNames"/>.
/// <see cref="AssistantName"/>: nombre del asistente central (la sesión controlador); null la apaga.
/// </summary>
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

/// <summary>Las sesiones writable guardadas: <see cref="All"/> o la lista de nombres (vacía: ninguna).</summary>
public sealed record UserConfigWritableSessions(bool All, IReadOnlyList<string> Names);

/// <summary>
/// Vuelca las respuestas del setup sobre el config.json que ya tenga el usuario: cambia solo las claves que pregunta el
/// setup y conserva el resto, así que correrlo de nuevo no borra lo que se haya agregado a mano.
/// </summary>
public static class UserConfigSetup {

    private const string TelegramChannel = "Telegram";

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

    /// <summary>Un texto que ya tiene guardado el usuario (el token, la carpeta), para proponerlo al repetir el setup. Null si no hay.</summary>
    public static string? SavedValue(JsonObject config, string section, string key) {
        return config[section] is JsonObject values && Text(values[key]) is { } text && !string.IsNullOrWhiteSpace(text) ? text : null;
    }

    /// <summary>El nombre del asistente central guardado; null si está apagado o nunca se configuró.</summary>
    public static string? SavedAssistantName(JsonObject config) {
        if(config["Herdr"] is not JsonObject herdr || herdr["Controller"] is not JsonObject controller) {
            return null;
        }

        var enabled = controller["Enabled"] is JsonValue value && value.TryGetValue<bool>(out var on) && on;
        return enabled ? Text(controller["Name"]) ?? "controlador" : null;
    }

    /// <summary>Las sesiones writable que ya tiene guardadas el usuario, para proponerlas al repetir el setup. Null si nunca se configuraron.</summary>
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
            string.Equals(Text(owner["Channel"]), TelegramChannel, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Text(owner["ExternalUserId"]), ownerId, StringComparison.Ordinal));
        if(existing == null) {
            existing = new JsonObject { ["Channel"] = TelegramChannel, ["ExternalUserId"] = ownerId };
            owners.Add(existing);
        }

        if(!string.IsNullOrWhiteSpace(answers.OwnerName)) {
            existing["DisplayName"] = answers.OwnerName;
        }
    }

    /// <summary>Un id puede venir escrito como número o como texto.</summary>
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
