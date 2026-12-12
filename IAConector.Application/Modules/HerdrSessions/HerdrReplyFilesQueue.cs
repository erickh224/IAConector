using System.Collections.Concurrent;
using IAConector.Application.Modules.SessionMedia;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrReplyFilesQueue {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<HerdrReplyFilesQueue> _logger;
    private readonly ConcurrentQueue<QueuedReplyFiles> _queue = new();
    private readonly object _sync = new();
    private Task _sending = Task.CompletedTask;

    public HerdrReplyFilesQueue(IServiceScopeFactory scopeFactory, ILogger<HerdrReplyFilesQueue> logger) {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public Task Sent {
        get {
            lock(_sync) {
                return _sending;
            }
        }
    }

    public void Enqueue(QueuedReplyFiles files) {
        _queue.Enqueue(files);
    }

    public void StartSending(CancellationToken cancellationToken) {
        lock(_sync) {
            if(_queue.IsEmpty) {
                return;
            }

            var previous = _sending;
            _sending = Task.Run(async () => {
                await previous;
                await SendQueuedAsync(cancellationToken);
            }, CancellationToken.None);
        }
    }

    private async Task SendQueuedAsync(CancellationToken cancellationToken) {
        while(!cancellationToken.IsCancellationRequested && _queue.TryDequeue(out var queued)) {
            try {
                using var scope = _scopeFactory.CreateScope();
                if(scope.ServiceProvider.GetService<ISessionMediaSender>() is { } sender) {
                    await sender.SendReferencedFilesAsync(queued.Files.Answer, queued.Files.SessionFolder, queued.Channel, queued.ConversationId, cancellationToken);
                }
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                return;
            } catch(Exception ex) {
                _logger.LogWarning("No pude mandar los archivos que menciona la respuesta de {Origin}: {Error}", queued.Origin, ex.Message);
            }
        }
    }
}
