using System.Text.Json;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Diagnostics;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

public sealed class TelegramUpdatePoller {

    public const int MaxHandOffAttempts = 5;

    public const string NotProcessedNotice = "⚠️ No pude procesar tu mensaje: el bot no logró guardarlo después de varios intentos. Envíalo de nuevo en un momento.";

    private static readonly TimeSpan _maxBackoff = TimeSpan.FromSeconds(30);

    private readonly ITelegramBotApi _botApi;
    private readonly TelegramUpdateOffsetStore _offsetStore;
    private readonly ITelegramUpdateSink _sink;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly string _botId;
    private bool _offsetSaveFailureLogged;
    private long? _failingUpdateId;
    private int _handOffFailures;

    public TelegramUpdatePoller(
        ITelegramBotApi botApi,
        TelegramUpdateOffsetStore offsetStore,
        ITelegramUpdateSink sink,
        IOptionsMonitor<TelegramOptions> options,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        TimeProvider timeProvider,
        ILogger logger) {
        _botApi = botApi;
        _offsetStore = offsetStore;
        _sink = sink;
        _options = options;
        _forumOptions = forumOptions;
        _timeProvider = timeProvider;
        _logger = logger;
        _botId = TelegramUpdateOffsetStore.BotIdOf(options.CurrentValue.BotToken);
        Offset = offsetStore.Load(_botId);
    }

    public long Offset { get; private set; }

    public Func<int, TimeSpan> Backoff { get; init; } = DefaultBackoff;

    public BotHealth? Health { get; init; }

    public static TimeSpan DefaultBackoff(int consecutiveFailures) {
        var seconds = Math.Pow(2, Math.Clamp(consecutiveFailures - 1, 0, 10));
        return TimeSpan.FromSeconds(Math.Min(seconds, _maxBackoff.TotalSeconds));
    }

    public async Task RunAsync(CancellationToken cancellationToken) {
        if(!await StopWebhookAsync(cancellationToken)) {
            return;
        }

        _logger.LogInformation("Telegram polling iniciado desde el offset {Offset}.", Offset);
        var failures = 0;
        while(!cancellationToken.IsCancellationRequested) {
            var options = _options.CurrentValue;
            if(!IsPollingEnabled(options)) {
                _logger.LogInformation("Telegram polling detenido por configuración.");
                return;
            }

            ForgetStaleOffset();
            IReadOnlyList<JsonElement> updates;
            try {
                updates = await _botApi.GetUpdatesAsync(Offset, Math.Clamp(options.PollingTimeoutSeconds, 1, 50), cancellationToken);
                failures = 0;
                Health?.TelegramSucceeded(_timeProvider.GetUtcNow());
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) {
                failures++;
                Health?.TelegramFailed(_timeProvider.GetUtcNow());
                await WaitAfterFailureAsync(ex, "getUpdates", failures, cancellationToken);
                continue;
            }

            if(!await DispatchAsync(updates, cancellationToken)) {
                await Task.Delay(Backoff(_handOffFailures), _timeProvider, cancellationToken);
            }
        }
    }

    public async Task<bool> DispatchAsync(IReadOnlyList<JsonElement> updates, CancellationToken cancellationToken) {
        foreach(var update in updates) {
            cancellationToken.ThrowIfCancellationRequested();
            var updateId = ReadUpdateId(update);
            try {
                await HandleAsync(update, cancellationToken);
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) when(cancellationToken.IsCancellationRequested) {
                throw new OperationCanceledException("Se canceló mientras se atendía el update; no se confirma.", ex, cancellationToken);
            } catch(MessageHandOffException ex) when(updateId is { } failed) {
                if(!await GiveUpAfterRepeatedFailuresAsync(failed, update, ex.InnerException!, cancellationToken)) {
                    return false;
                }
            } catch(Exception ex) {
                _logger.LogError(ex, "El update {UpdateId} de Telegram falló; se sigue con el siguiente.", updateId);
            }

            if(updateId is { } id) {
                ForgetFailures(id);
                Advance(id + 1);
            }
        }

        return true;
    }

    private async Task HandleAsync(JsonElement update, CancellationToken cancellationToken) {
        if(TelegramPairingUpdateReader.TryRead(update, _options.CurrentValue.BotUsername) is { } signal && await _sink.OnPairingSignalAsync(signal, cancellationToken)) {
            return;
        }

        var callback = TelegramUpdateParser.TryParseCallbackQuery(update);
        if(callback != null) {
            await _sink.OnCallbackAsync(callback, cancellationToken);
            return;
        }

        var message = TelegramUpdateParser.TryParseUpdate(update, _options.CurrentValue, _forumOptions.CurrentValue);
        if(message == null) {
            return;
        }

        try {
            await _sink.OnMessageAsync(message, cancellationToken);
        } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
            throw new MessageHandOffException(ex);
        }
    }

    private async Task<bool> GiveUpAfterRepeatedFailuresAsync(long updateId, JsonElement update, Exception error, CancellationToken cancellationToken) {
        if(_failingUpdateId != updateId) {
            _failingUpdateId = updateId;
            _handOffFailures = 0;
        }

        _handOffFailures++;
        if(_handOffFailures < MaxHandOffAttempts) {
            _logger.LogWarning(error, "No pude encolar el update {UpdateId} de Telegram (intento {Attempt} de {Max}); no lo confirmo y lo vuelvo a pedir.",
                updateId, _handOffFailures, MaxHandOffAttempts);
            return false;
        }

        _logger.LogError(error, "No pude encolar el update {UpdateId} de Telegram tras {Max} intentos: se lo aviso a quien lo escribió y sigo con el siguiente.",
            updateId, MaxHandOffAttempts);
        await NotifyNotProcessedAsync(update, cancellationToken);
        return true;
    }

    private async Task NotifyNotProcessedAsync(JsonElement update, CancellationToken cancellationToken) {
        if(!TryReadOrigin(update, out var chatId, out var threadId, out var messageId)) {
            return;
        }

        try {
            await _botApi.SendTextAsync(chatId, threadId, NotProcessedNotice, messageId, cancellationToken: cancellationToken);
        } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
            _logger.LogWarning(ex, "Tampoco pude avisarle al chat {ChatId} que su mensaje no se procesó.", chatId);
        }
    }

    private void ForgetFailures(long updateId) {
        if(_failingUpdateId == updateId) {
            _failingUpdateId = null;
            _handOffFailures = 0;
        }
    }

    private static bool TryReadOrigin(JsonElement update, out string chatId, out long? threadId, out string? messageId) {
        chatId = string.Empty;
        threadId = null;
        messageId = null;
        if(!update.TryGetProperty("message", out var message) && !update.TryGetProperty("edited_message", out message)) {
            return false;
        }

        if(!message.TryGetProperty("chat", out var chat) || !chat.TryGetProperty("id", out var id) || !id.TryGetInt64(out var chatNumber)) {
            return false;
        }

        chatId = chatNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if(message.TryGetProperty("is_topic_message", out var isTopic) && isTopic.ValueKind == JsonValueKind.True
            && message.TryGetProperty("message_thread_id", out var thread) && thread.TryGetInt64(out var threadNumber)) {
            threadId = threadNumber;
        }

        if(message.TryGetProperty("message_id", out var messageIdElement) && messageIdElement.TryGetInt64(out var messageNumber)) {
            messageId = messageNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        return true;
    }

    private void Advance(long offset) {
        if(offset <= Offset) {
            return;
        }

        Offset = offset;
        if(_offsetStore.Save(_botId, offset)) {
            _offsetSaveFailureLogged = false;
        } else if(!_offsetSaveFailureLogged) {
            _offsetSaveFailureLogged = true;
            _logger.LogWarning("No se pudo guardar el offset de Telegram en {Path}; sigue en memoria.", _offsetStore.FilePath);
        }
    }

    private void ForgetStaleOffset() {
        if(Offset > 0 && _offsetStore.Load(_botId) == 0) {
            _logger.LogInformation("Más de {Hours} h sin updates de Telegram: se vuelve a pedir desde el offset 0.", TelegramUpdateOffsetStore.MaxAge.TotalHours);
            Offset = 0;
        }
    }

    private async Task<bool> StopWebhookAsync(CancellationToken cancellationToken) {
        for(var failures = 1; ; failures++) {
            if(!IsPollingEnabled(_options.CurrentValue)) {
                return false;
            }

            try {
                await _botApi.DeleteWebhookAsync(cancellationToken);
                return true;
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) {
                await WaitAfterFailureAsync(ex, "deleteWebhook", failures, cancellationToken);
            }
        }
    }

    private async Task WaitAfterFailureAsync(Exception ex, string method, int failures, CancellationToken cancellationToken) {
        var wait = Backoff(failures);
        _logger.LogWarning(ex, "Telegram {Method} falló ({Failures} seguidas); reintento en {Seconds}s.", method, failures, wait.TotalSeconds);
        await Task.Delay(wait, _timeProvider, cancellationToken);
    }

    private static bool IsPollingEnabled(TelegramOptions options) {
        return options.Enabled && options.UsePolling && !string.IsNullOrWhiteSpace(options.BotToken);
    }

    private static long? ReadUpdateId(JsonElement update) {
        return update.TryGetProperty("update_id", out var prop) && prop.TryGetInt64(out var id) ? id : null;
    }

    private sealed class MessageHandOffException(Exception inner) : Exception("No se pudo encolar el mensaje.", inner);
}
