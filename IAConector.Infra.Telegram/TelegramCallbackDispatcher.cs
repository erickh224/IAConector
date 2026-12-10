using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace IAConector.Infra.Telegram;

public delegate Task TelegramCallbackHandler(TelegramCallbackQuery callback, TelegramCallbackAnswer answer, CancellationToken cancellationToken);

/// <summary>
/// Atiende los botones fuera del loop de polling: un botón lento (herdr ocupado, limitador de envíos) no congela la
/// entrada de mensajes ni a los demás botones. Corre hasta <c>maxConcurrency</c> a la vez y encola hasta
/// <c>capacity</c>; si la cola está llena el botón se rechaza en el acto. Telegram exige responder el callback en
/// unos 15 s: si el handler no respondió en <see cref="AckDeadline"/>, se responde "Procesando…" y el resultado
/// llega después como edición o mensaje.
/// </summary>
public sealed class TelegramCallbackDispatcher {

    public const string SlowAck = "Procesando…";
    public const string BusyAck = "Hay muchos botones en curso; intenta de nuevo en un momento.";
    public const string FailureAck = "No pude procesar el botón.";

    private readonly ITelegramBotApi _botApi;
    private readonly TelegramCallbackHandler _handler;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly Channel<TelegramCallbackQuery> _queue;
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
        _queue = Channel.CreateBounded<TelegramCallbackQuery>(new BoundedChannelOptions(Math.Max(1, capacity)) {
            FullMode = BoundedChannelFullMode.Wait
        });
    }

    public TimeSpan AckDeadline { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Encola el botón sin esperar a que se atienda. Con la cola llena lo rechaza respondiéndolo de inmediato.</summary>
    public async Task DispatchAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken) {
        if(_queue.Writer.TryWrite(callback)) {
            return;
        }

        _logger.LogWarning("Cola de botones llena; se rechaza {Data}.", callback.Data);
        await Answer(callback).AnswerAsync(BusyAck, cancellationToken);
    }

    /// <summary>Corre los workers hasta que se cancela.</summary>
    public Task RunAsync(CancellationToken cancellationToken) {
        return Task.WhenAll(Enumerable.Range(0, _maxConcurrency).Select(_ => ConsumeAsync(cancellationToken)));
    }

    private async Task ConsumeAsync(CancellationToken cancellationToken) {
        try {
            await foreach(var callback in _queue.Reader.ReadAllAsync(cancellationToken)) {
                try {
                    await ProcessAsync(callback, cancellationToken);
                } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                    return;
                } catch(Exception ex) {
                    _logger.LogError(ex, "Falló el botón {Data}.", callback.Data);
                }
            }
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
        }
    }

    private async Task ProcessAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken) {
        var answer = Answer(callback);
        var work = RunHandlerAsync(callback, answer, cancellationToken);

        using(var deadlineCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)) {
            var deadline = Task.Delay(AckDeadline, _timeProvider, deadlineCts.Token);
            if(await Task.WhenAny(work, deadline) != work && !answer.IsAnswered) {
                await answer.AnswerAsync(SlowAck, cancellationToken);
            }

            deadlineCts.Cancel();
        }

        await work;
        await answer.AnswerAsync(null, cancellationToken);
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
}
