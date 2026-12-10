using System.Text.Json;
using IAConector.Abstractions.Chat;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

/// <summary>
/// Long polling de Telegram que no se cae: un getUpdates fallido (red, JSON inválido, timeout, 409) se reintenta con
/// espera creciente, cada update se atiende aislado (si uno falla se registra y se sigue con el próximo) y el offset
/// avanza y se guarda después de cada uno, así que nunca se vuelve a pedir el lote entero.
/// </summary>
public sealed class TelegramUpdatePoller {

    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);

    private readonly ITelegramBotApi _botApi;
    private readonly TelegramUpdateOffsetStore _offsetStore;
    private readonly ITelegramUpdateSink _sink;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly string _botId;
    private bool _offsetSaveFailureLogged;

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

    /// <summary>1 s, 2 s, 4 s… hasta 30 s según los fallos seguidos.</summary>
    public static TimeSpan DefaultBackoff(int consecutiveFailures) {
        var seconds = Math.Pow(2, Math.Clamp(consecutiveFailures - 1, 0, 10));
        return TimeSpan.FromSeconds(Math.Min(seconds, MaxBackoff.TotalSeconds));
    }

    /// <summary>Corre hasta que se cancela o la configuración apaga el polling.</summary>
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
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) {
                failures++;
                await WaitAfterFailureAsync(ex, "getUpdates", failures, cancellationToken);
                continue;
            }

            await DispatchAsync(updates, cancellationToken);
        }
    }

    public async Task DispatchAsync(IReadOnlyList<JsonElement> updates, CancellationToken cancellationToken) {
        foreach(var update in updates) {
            cancellationToken.ThrowIfCancellationRequested();
            var updateId = ReadUpdateId(update);
            try {
                await HandleAsync(update, cancellationToken);
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) when(cancellationToken.IsCancellationRequested) {
                throw new OperationCanceledException("Se canceló mientras se atendía el update; no se confirma.", ex, cancellationToken);
            } catch(Exception ex) {
                _logger.LogError(ex, "El update {UpdateId} de Telegram falló; se sigue con el siguiente.", updateId);
            }

            if(updateId is { } id) {
                Advance(id + 1);
            }
        }
    }

    private async Task HandleAsync(JsonElement update, CancellationToken cancellationToken) {
        var callback = TelegramUpdateParser.TryParseCallbackQuery(update);
        if(callback != null) {
            await _sink.OnCallbackAsync(callback, cancellationToken);
            return;
        }

        var message = TelegramUpdateParser.TryParseUpdate(update, _options.CurrentValue, _forumOptions.CurrentValue);
        if(message != null) {
            await _sink.OnMessageAsync(message, cancellationToken);
        }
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

    /// <summary>
    /// Tras <see cref="TelegramUpdateOffsetStore.MaxAge"/> sin updates el offset ya no sirve (ver el store) y puede
    /// esconder los update_id nuevos si Telegram los reinició más abajo; desde 0 solo llegan los no confirmados.
    /// </summary>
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
}
