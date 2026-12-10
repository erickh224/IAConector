using System.Collections.Concurrent;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.ChatAssistant;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Services.Agents;

/// <summary>
/// Corre un job ya reclamado sin que se duplique. Mientras el turno corre renueva el lease cada tercio de su
/// duración, así un turno largo nunca vence y el reaper no lo entrega a otro worker en paralelo. Si el turno terminó
/// bien, el job nunca vuelve a la cola: si marcarlo completo falla, se reintenta y, si sigue fallando, queda pendiente
/// en memoria hasta que <see cref="FlushPendingCompletionsAsync"/> lo logre (el reaper lo llama antes de recuperar leases).
/// </summary>
public sealed class AgentJobRunner {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<Guid, byte> _pendingCompletions = new();

    public AgentJobRunner(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger logger) {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public int CompletionAttempts { get; init; } = 3;

    public TimeSpan CompletionRetryDelay { get; init; } = TimeSpan.FromSeconds(2);

    public IReadOnlyCollection<Guid> PendingCompletions => _pendingCompletions.Keys.ToList();

    public async Task RunAsync(ClaimedAgentJob job, string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken) {
        Exception? failure = null;
        using(var leaseCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)) {
            var lease = KeepLeaseAsync(job.Id, workerId, leaseDuration, leaseCts.Token);
            try {
                using var scope = _scopeFactory.CreateScope();
                var chatAssistant = scope.ServiceProvider.GetRequiredService<IChatAssistantAppService>();
                await chatAssistant.HandleInboundAsync(job.Message, cancellationToken);
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) {
                failure = ex;
            } finally {
                leaseCts.Cancel();
                await lease;
            }
        }

        if(failure == null) {
            await CompleteAsync(job.Id, cancellationToken);
            return;
        }

        _logger.LogError(failure, "Job {JobId} falló (intento {Attempt}/{MaxAttempts}) canal={Channel}",
            job.Id, job.Attempts, job.MaxAttempts, job.Message.Channel);
        await FailAsync(job.Id, GetFullErrorMessage(failure), cancellationToken);
    }

    /// <summary>Marca completos los jobs que terminaron bien pero no se pudieron cerrar. True si no queda ninguno pendiente.</summary>
    public async Task<bool> FlushPendingCompletionsAsync(CancellationToken cancellationToken) {
        foreach(var jobId in _pendingCompletions.Keys) {
            try {
                await WithQueueAsync(queue => queue.CompleteAsync(jobId, cancellationToken));
                _pendingCompletions.TryRemove(jobId, out _);
                _logger.LogInformation("Job {JobId} marcado completo en un reintento.", jobId);
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) {
                _logger.LogWarning(ex, "Job {JobId} sigue sin poder marcarse completo.", jobId);
            }
        }

        return _pendingCompletions.IsEmpty;
    }

    private async Task KeepLeaseAsync(Guid jobId, string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken) {
        var interval = leaseDuration / 3;
        try {
            while(true) {
                await Task.Delay(interval, _timeProvider, cancellationToken);
                try {
                    var renewed = await QueryQueueAsync(queue => queue.RenewLeaseAsync(jobId, workerId, leaseDuration, cancellationToken));
                    if(!renewed) {
                        _logger.LogWarning("Job {JobId}: el lease ya no es de {Worker}; se deja de renovar.", jobId, workerId);
                        return;
                    }
                } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                    return;
                } catch(Exception ex) {
                    _logger.LogWarning(ex, "Job {JobId}: no se pudo renovar el lease; se reintenta en {Seconds}s.", jobId, interval.TotalSeconds);
                }
            }
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
        }
    }

    private async Task CompleteAsync(Guid jobId, CancellationToken cancellationToken) {
        for(var attempt = 1; ; attempt++) {
            try {
                await WithQueueAsync(queue => queue.CompleteAsync(jobId, cancellationToken));
                return;
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                _pendingCompletions.TryAdd(jobId, 0);
                throw;
            } catch(Exception ex) when(attempt < CompletionAttempts) {
                _logger.LogWarning(ex, "Job {JobId} terminó bien pero no se pudo marcar completo (intento {Attempt}); se reintenta.", jobId, attempt);
                await Task.Delay(CompletionRetryDelay, _timeProvider, cancellationToken);
            } catch(Exception ex) {
                _pendingCompletions.TryAdd(jobId, 0);
                _logger.LogError(ex, "Job {JobId} terminó bien pero no se pudo marcar completo; queda pendiente para no repetirlo.", jobId);
                return;
            }
        }
    }

    private async Task FailAsync(Guid jobId, string error, CancellationToken cancellationToken) {
        try {
            await WithQueueAsync(queue => queue.FailAsync(jobId, error, cancellationToken));
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        } catch(Exception ex) {
            _logger.LogError(ex, "Job {JobId}: no se pudo registrar el fallo; lo recupera el reaper cuando venza el lease.", jobId);
        }
    }

    private async Task WithQueueAsync(Func<IAgentJobQueue, Task> action) {
        await QueryQueueAsync(async queue => {
            await action(queue);
            return true;
        });
    }

    private async Task<T> QueryQueueAsync<T>(Func<IAgentJobQueue, Task<T>> action) {
        using var scope = _scopeFactory.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<IAgentJobQueue>());
    }

    private static string GetFullErrorMessage(Exception ex) {
        var messages = new List<string>();
        for(var current = ex; current != null; current = current.InnerException) {
            if(!string.IsNullOrWhiteSpace(current.Message)) {
                messages.Add(current.Message);
            }
        }

        return string.Join(" | ", messages.Distinct());
    }
}
