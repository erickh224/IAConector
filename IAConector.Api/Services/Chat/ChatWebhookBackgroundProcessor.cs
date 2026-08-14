using Maxxa.Shared.Abstractions.Chat.Models;
using Maxxa.Shared.Abstractions.Persistence;

namespace IAConector.Api.Services.Chat;

/// <summary>
/// Punto de entrada para procesar un mensaje entrante de forma asíncrona. Sólo encola:
/// el trabajo real lo hace <see cref="AgentJobProcessorService"/> leyendo de <c>agent_jobs</c>.
/// Antes esto era un <c>Task.Run</c> fire-and-forget — si el proceso moría a mitad de un turno,
/// el mensaje desaparecía sin dejar rastro. Ahora queda en la base hasta que se procese.
/// </summary>
public sealed class ChatWebhookBackgroundProcessor {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ChatWebhookBackgroundProcessor> _logger;

    public ChatWebhookBackgroundProcessor(IServiceScopeFactory scopeFactory, ILogger<ChatWebhookBackgroundProcessor> logger) {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task EnqueueAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        using var scope = _scopeFactory.CreateScope();
        var jobQueue = scope.ServiceProvider.GetRequiredService<IAgentJobQueue>();

        try {
            await jobQueue.EnqueueAsync(message, cancellationToken: cancellationToken);
        } catch(Exception ex) {
            _logger.LogError(ex, "No se pudo encolar el mensaje {MessageId} del canal {Channel}", message.MessageId, message.Channel);
        }
    }
}
