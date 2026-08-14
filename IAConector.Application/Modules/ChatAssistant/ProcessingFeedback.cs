using Maxxa.Shared.Abstractions.Chat;
using Maxxa.Shared.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.ChatAssistant;

/// <summary>
/// Mantiene "escribiendo…" y, si el turno se alarga, un mensaje de progreso editable con el
/// tiempo transcurrido. Se detiene apenas hay respuesta para mostrar; si llegó a mandar el
/// mensaje de progreso, lo cierra con un aviso en vez de dejarlo mostrando "trabajando…" para
/// siempre — la respuesta real llega aparte (así queda buscable en el historial del chat).
/// </summary>
internal sealed class ProcessingFeedback {

    private static readonly TimeSpan _tickInterval = TimeSpan.FromSeconds(4);

    private readonly IChatTypingIndicator? _typingIndicator;
    private readonly IChatProgressReporter? _progressReporter;
    private readonly InboundChatMessage _message;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _cts;
    private readonly Task _loopTask;
    private string? _progressHandle;
    private bool _stopped;

    private ProcessingFeedback(
        IChatTypingIndicator? typingIndicator,
        IChatProgressReporter? progressReporter,
        InboundChatMessage message,
        ILogger logger,
        CancellationToken parentCancellationToken) {
        _typingIndicator = typingIndicator;
        _progressReporter = progressReporter;
        _message = message;
        _logger = logger;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(parentCancellationToken);
        _loopTask = RunAsync(_cts.Token);
    }

    public static ProcessingFeedback Start(
        IEnumerable<IChatTypingIndicator> typingIndicators,
        IEnumerable<IChatProgressReporter> progressReporters,
        InboundChatMessage message,
        ILogger logger,
        CancellationToken cancellationToken) {
        var typingIndicator = typingIndicators.FirstOrDefault(x => x.Channel == message.Channel);
        var progressReporter = progressReporters.FirstOrDefault(x => x.Channel == message.Channel);
        return new ProcessingFeedback(typingIndicator, progressReporter, message, logger, cancellationToken);
    }

    /// <summary>Corta el loop y, si se llegó a mandar un mensaje de progreso, lo cierra con un aviso final. Segura de llamar más de una vez.</summary>
    public async Task StopAsync() {
        if(_stopped) {
            return;
        }
        _stopped = true;

        if(!_cts.IsCancellationRequested) {
            _cts.Cancel();
        }

        try {
            await _loopTask;
        } catch(OperationCanceledException) {
            // Esperado.
        }

        if(_progressHandle != null && _progressReporter != null) {
            try {
                await _progressReporter.UpdateAsync(
                    _message.ConversationId, _progressHandle,
                    "✅ Listo — la respuesta llegó como mensaje aparte.", CancellationToken.None);
            } catch(Exception ex) {
                _logger.LogWarning(ex, "No se pudo cerrar el mensaje de progreso en el canal {Channel}", _message.Channel);
            }
        }

        _cts.Dispose();
    }

    private async Task RunAsync(CancellationToken cancellationToken) {
        if(_typingIndicator == null && _progressReporter == null) {
            return;
        }

        var startedAt = DateTime.UtcNow;
        var tick = 0;

        try {
            while(!cancellationToken.IsCancellationRequested) {
                if(_typingIndicator != null) {
                    await _typingIndicator.SendTypingAsync(_message.ConversationId, cancellationToken);
                }

                // Recién desde el segundo tick (~4s): si la respuesta llega antes, no vale la pena
                // mandar un mensaje de progreso que quedaría huérfano al instante.
                if(_progressReporter != null && tick >= 1) {
                    var elapsedSeconds = (DateTime.UtcNow - startedAt).TotalSeconds;
                    var text = $"🧠 Trabajando en tu consulta… ({elapsedSeconds:F0}s)";
                    if(_progressHandle == null) {
                        _progressHandle = await _progressReporter.StartAsync(_message.ConversationId, text, cancellationToken);
                    } else {
                        await _progressReporter.UpdateAsync(_message.ConversationId, _progressHandle, text, cancellationToken);
                    }
                }

                tick++;
                await Task.Delay(_tickInterval, cancellationToken);
            }
        } catch(OperationCanceledException) {
            // Esperado: se cancela apenas hay respuesta para mostrar.
        } catch(Exception ex) {
            _logger.LogWarning(ex, "No se pudo mantener el feedback de procesamiento en el canal {Channel}", _message.Channel);
        }
    }
}
