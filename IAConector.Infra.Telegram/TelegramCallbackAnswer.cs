using Microsoft.Extensions.Logging;

namespace IAConector.Infra.Telegram;

/// <summary>
/// El answerCallbackQuery de un botón apretado. Telegram lo acepta una sola vez: la primera respuesta gana y las
/// demás se ignoran. Si falla se registra y no se propaga: es apagar el "cargando…", no el trabajo del botón.
/// </summary>
public sealed class TelegramCallbackAnswer {

    private readonly ITelegramBotApi _botApi;
    private readonly string _callbackQueryId;
    private readonly ILogger _logger;
    private int _answered;

    public TelegramCallbackAnswer(ITelegramBotApi botApi, string callbackQueryId, ILogger logger) {
        _botApi = botApi;
        _callbackQueryId = callbackQueryId;
        _logger = logger;
    }

    public bool IsAnswered => Volatile.Read(ref _answered) == 1;

    public async Task AnswerAsync(string? text, CancellationToken cancellationToken = default) {
        if(Interlocked.Exchange(ref _answered, 1) == 1) {
            return;
        }

        try {
            await _botApi.AnswerCallbackQueryAsync(_callbackQueryId, text, cancellationToken);
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        } catch(Exception ex) {
            _logger.LogWarning(ex, "No se pudo responder el botón {CallbackQueryId}.", _callbackQueryId);
        }
    }
}
