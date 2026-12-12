using System.Net;
using System.Text;
using System.Text.Json;

namespace IAConector.Infra.Telegram.Setup;

public sealed record TelegramBotIdentity(long Id, string Username, string? FirstName);

public sealed record TelegramSetupResult<T>(T? Value, string? Error, HttpStatusCode? StatusCode) {
    public bool Ok => Error == null;

    public bool IsConflict => StatusCode == HttpStatusCode.Conflict;

    public bool IsUnauthorized => StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound;
}

public sealed record TelegramTokenCheck(TelegramBotIdentity? Bot, string? Problem) {
    public bool Ok => Bot != null;
}

public sealed class TelegramSetupClient {

    public const string DefaultApiBaseUrl = "https://api.telegram.org";
    public const int MaxMessageChars = 4096;

    private readonly HttpClient _http;
    private readonly string _apiBaseUrl;

    public TelegramSetupClient(HttpClient http, string apiBaseUrl = DefaultApiBaseUrl) {
        _http = http;
        _apiBaseUrl = apiBaseUrl.TrimEnd('/');
    }

    public async Task<TelegramSetupResult<TelegramBotIdentity>> GetMeAsync(string token, CancellationToken cancellationToken) {
        var response = await CallAsync(token, "getMe", "{}", cancellationToken);
        if(!response.Ok) {
            return new TelegramSetupResult<TelegramBotIdentity>(null, response.Error, response.StatusCode);
        }

        var result = response.Value;
        var username = result.TryGetProperty("username", out var u) ? u.GetString() : null;
        if(!result.TryGetProperty("id", out var id) || !id.TryGetInt64(out var botId) || string.IsNullOrWhiteSpace(username)) {
            return new TelegramSetupResult<TelegramBotIdentity>(null, "Telegram respondió getMe sin el id o el usuario del bot.", response.StatusCode);
        }

        var firstName = result.TryGetProperty("first_name", out var f) ? f.GetString() : null;
        return new TelegramSetupResult<TelegramBotIdentity>(new TelegramBotIdentity(botId, username, firstName), null, response.StatusCode);
    }

    public async Task<TelegramTokenCheck> CheckTokenAsync(string token, CancellationToken cancellationToken) {
        if(!TelegramSetupDetector.LooksLikeBotToken(token)) {
            return new TelegramTokenCheck(null, "Eso no parece un token de bot: son números, dos puntos y una clave larga (123456789:AA...).");
        }

        var me = await GetMeAsync(token, cancellationToken);
        if(me.Ok) {
            return new TelegramTokenCheck(me.Value, null);
        }

        return new TelegramTokenCheck(null, me.IsUnauthorized
            ? "Telegram no reconoce ese token. Cópialo de nuevo desde @BotFather."
            : $"No pude validar el token: {me.Error}");
    }

    public Task<TelegramSetupResult<JsonElement>> GetUpdatesAsync(string token, long offset, int timeoutSeconds, CancellationToken cancellationToken) {
        var body = JsonSerializer.Serialize(new Dictionary<string, object> {
            ["offset"] = offset,
            ["timeout"] = timeoutSeconds,
            ["allowed_updates"] = new[] { "message", "edited_message", "my_chat_member" }
        });
        return CallAsync(token, "getUpdates", body, cancellationToken);
    }

    public async Task<TelegramSetupResult<int>> SendMessageAsync(string token, string chatId, long? messageThreadId, string text, CancellationToken cancellationToken) {
        var parts = 0;
        foreach(var part in Split(text)) {
            var body = new Dictionary<string, object> { ["chat_id"] = chatId, ["text"] = part };
            if(messageThreadId is { } thread) {
                body["message_thread_id"] = thread;
            }

            var response = await CallAsync(token, "sendMessage", JsonSerializer.Serialize(body), cancellationToken);
            if(!response.Ok) {
                return new TelegramSetupResult<int>(parts, response.Error, response.StatusCode);
            }

            parts++;
        }

        return new TelegramSetupResult<int>(parts, null, HttpStatusCode.OK);
    }

    private static IEnumerable<string> Split(string text) {
        var start = 0;
        while(start < text.Length) {
            var length = Math.Min(MaxMessageChars, text.Length - start);
            if(start + length < text.Length && char.IsHighSurrogate(text[start + length - 1])) {
                length--;
            }

            yield return text.Substring(start, length);
            start += length;
        }
    }

    private async Task<TelegramSetupResult<JsonElement>> CallAsync(string token, string method, string body, CancellationToken cancellationToken) {
        if(!TelegramSetupDetector.LooksLikeBotToken(token)) {
            return new TelegramSetupResult<JsonElement>(default, "El token no tiene la forma de un token de bot (números, dos puntos y una clave larga).", null);
        }

        HttpResponseMessage response;
        try {
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            response = await _http.PostAsync($"{_apiBaseUrl}/bot{token.Trim()}/{method}", content, cancellationToken);
        } catch(HttpRequestException ex) {
            return new TelegramSetupResult<JsonElement>(default, $"No pude conectarme con Telegram ({ex.HttpRequestError}).", null);
        } catch(TaskCanceledException) when(!cancellationToken.IsCancellationRequested) {
            return new TelegramSetupResult<JsonElement>(default, "Telegram no respondió a tiempo.", null);
        }

        using(response) {
            JsonElement root;
            try {
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
                root = document.RootElement.Clone();
            } catch(JsonException) {
                return new TelegramSetupResult<JsonElement>(default, $"Telegram respondió {(int)response.StatusCode} sin JSON.", response.StatusCode);
            }

            if(root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True && root.TryGetProperty("result", out var result)) {
                return new TelegramSetupResult<JsonElement>(result, null, response.StatusCode);
            }

            var description = root.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String ? d.GetString() : null;
            return new TelegramSetupResult<JsonElement>(default, description ?? $"Telegram respondió {(int)response.StatusCode}.", response.StatusCode);
        }
    }
}
