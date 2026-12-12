using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Persistence;

namespace IAConector.Worker.Services.Chat;

/// <summary>
/// Punto de entrada para procesar un mensaje entrante de forma asíncrona. Sólo encola:
/// el trabajo real lo hace <see cref="AgentJobProcessorService"/> leyendo de <c>agent_jobs</c>.
/// Antes esto era un <c>Task.Run</c> fire-and-forget — si el proceso moría a mitad de un turno,
/// el mensaje desaparecía sin dejar rastro. Ahora queda en la base hasta que se procese.
/// Un mensaje que el canal reentrega (mismo chat y message_id) se encola una sola vez. Si no se pudo encolar, el error
/// sube a quien lo entregó para que lo reintente: el polling de Telegram no confirma ese update y un webhook responde
/// con error, así que el canal lo vuelve a mandar.
/// </summary>
public sealed class ChatWebhookBackgroundProcessor {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly InboundMessageDeduplicator _deduplicator;
    private readonly ILogger<ChatWebhookBackgroundProcessor> _logger;

    public ChatWebhookBackgroundProcessor(IServiceScopeFactory scopeFactory, InboundMessageDeduplicator deduplicator, ILogger<ChatWebhookBackgroundProcessor> logger) {
        _scopeFactory = scopeFactory;
        _deduplicator = deduplicator;
        _logger = logger;
    }

    public async Task EnqueueAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        if(!_deduplicator.TryRegister(message)) {
            _logger.LogInformation("Mensaje {MessageId} del canal {Channel} repetido; ya se había encolado.", message.MessageId, message.Channel);
            return;
        }

        try {
            using var scope = _scopeFactory.CreateScope();
            var jobQueue = scope.ServiceProvider.GetRequiredService<IAgentJobQueue>();
            await jobQueue.EnqueueAsync(message, cancellationToken: cancellationToken);
        } catch(Exception) when(cancellationToken.IsCancellationRequested) {
            _deduplicator.Forget(message);
            throw;
        } catch(Exception ex) {
            _deduplicator.Forget(message);
            _logger.LogError(ex, "No se pudo encolar el mensaje {MessageId} del canal {Channel}", message.MessageId, message.Channel);
            throw;
        }
    }
}
