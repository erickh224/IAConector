using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace IAConector.Infra.Telegram;

public delegate Task TelegramCallbackHandler(TelegramCallbackQuery callback, TelegramCallbackAnswer answer, CancellationToken cancellationToken);

public sealed class TelegramCallbackDispatcher {

    public const string SlowAck = "Procesando…";
    public const string BusyAck = "Hay muchos botones en curso; intenta de nuevo en un momento.";
    public const string FailureAck = "No pude procesar el botón.";

    private readonly ITelegramBotApi _botApi;
    private readonly TelegramCallbackHandler _handler;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly Channel<PendingCallback> _queue;
    private readonly int _maxConcurrency;

    public TelegramCallbackDispatcher(
        ITelegramBotApi botApi,
        TelegramCallbackHandler handler,
        TimeProvider timeProvider,
        ILogger logger,
        int maxConcurrency = 4,
        int capacity = 64) {
        _botApi = botApi;
        _handler = handler;
        _timeProvider = timeProvider;
        _logger = logger;
        _maxConcurrency = Math.Max(1, maxConcurrency);
        _queue = Channel.CreateBounded<PendingCallback>(new BoundedChannelOptions(Math.Max(1, capacity)) {
            FullMode = BoundedChannelFullMode.Wait
        });
    }

    public TimeSpan AckDeadline { get; init; } = TimeSpan.FromSeconds(5);

    public async Task DispatchAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();
        var answer = Answer(callback);
        if(_queue.Writer.TryWrite(new PendingCallback(callback, answer))) {
            _ = AckIfSlowAsync(answer, cancellationToken);
            return;
        }

        _logger.LogWarning("Cola de botones llena; se rechaza {Data}.", callback.Data);
        await answer.AnswerAsync(BusyAck, cancellationToken);
    }

    public Task RunAsync(CancellationToken cancellationToken) {
        return Task.WhenAll(Enumerable.Range(0, _maxConcurrency).Select(_ => ConsumeAsync(cancellationToken)));
    }

    private async Task ConsumeAsync(CancellationToken cancellationToken) {
        try {
            await foreach(var pending in _queue.Reader.ReadAllAsync(cancellationToken)) {
                try {
                    await RunHandlerAsync(pending.Callback, pending.Answer, cancellationToken);
                    await pending.Answer.AnswerAsync(null, cancellationToken);
                } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                    return;
                } catch(Exception ex) {
                    _logger.LogError(ex, "Falló el botón {Data}.", pending.Callback.Data);
                }
            }
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
        }
    }

    private async Task AckIfSlowAsync(TelegramCallbackAnswer answer, CancellationToken cancellationToken) {
        try {
            await Task.Delay(AckDeadline, _timeProvider, cancellationToken);
            if(!answer.IsAnswered) {
                await answer.AnswerAsync(SlowAck, cancellationToken);
            }
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
        }
    }

    private async Task RunHandlerAsync(TelegramCallbackQuery callback, TelegramCallbackAnswer answer, CancellationToken cancellationToken) {
        try {
            await _handler(callback, answer, cancellationToken);
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        } catch(Exception ex) {
            _logger.LogError(ex, "Falló el botón {Data}.", callback.Data);
            await answer.AnswerAsync(FailureAck, cancellationToken);
        }
    }

    private TelegramCallbackAnswer Answer(TelegramCallbackQuery callback) {
        return new TelegramCallbackAnswer(_botApi, callback.Id, _logger);
    }

    private sealed record PendingCallback(TelegramCallbackQuery Callback, TelegramCallbackAnswer Answer);
}
