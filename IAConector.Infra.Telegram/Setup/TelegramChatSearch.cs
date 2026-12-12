using System.Text.Json;

namespace IAConector.Infra.Telegram.Setup;

public sealed record TelegramChatSearchResult(TelegramSetupDetection? Detection, string? Problem) {
    public bool Ok => Detection != null;
}

public sealed class TelegramChatSearch {

    public const int PollTimeoutSeconds = 5;

    public const int PollsPerAttempt = 12;

    public const string ConflictMessage = "Otro programa está leyendo los mensajes de este bot (¿IAConector ya está corriendo?) o el bot tiene un webhook. Detenlo y reintenta.";

    private readonly TelegramSetupClient _telegram;
    private readonly string _token;
    private readonly List<JsonElement> _updates = [];

    public TelegramChatSearch(TelegramSetupClient telegram, string token) {
        _telegram = telegram;
        _token = token;
    }

    public long Offset { get; private set; }

    public async Task<TelegramChatSearchResult> SearchAsync(Action? onAttempt, CancellationToken cancellationToken) {
        var detection = TelegramSetupDetector.Detect(_updates, Offset);
        for(var attempt = 0; attempt < PollsPerAttempt; attempt++) {
            var response = await _telegram.GetUpdatesAsync(_token, detection.NextOffset, PollTimeoutSeconds, cancellationToken);
            if(!response.Ok) {
                return new TelegramChatSearchResult(null, response.IsConflict ? ConflictMessage : $"Telegram respondió con un error: {response.Error}");
            }

            if(response.Value.ValueKind == JsonValueKind.Array) {
                _updates.AddRange(response.Value.EnumerateArray());
            }

            detection = TelegramSetupDetector.Detect(_updates, Offset);
            if(detection.ForumGroup != null) {
                break;
            }

            onAttempt?.Invoke();
        }

        Offset = detection.NextOffset;
        return new TelegramChatSearchResult(detection, null);
    }

    public void Forget() {
        _updates.Clear();
    }

    public Task AcknowledgeAsync(CancellationToken cancellationToken) {
        return _telegram.GetUpdatesAsync(_token, Offset, 0, cancellationToken);
    }
}
