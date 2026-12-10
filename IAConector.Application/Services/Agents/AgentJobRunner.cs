using System.Collections.Concurrent;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.ChatAssistant;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Services.Agents;

/// <summary>
/// Corre un job ya reclamado sin que se duplique. Mientras el turno corre renueva el lease cada tercio de su
/// duración (y a los pocos segundos si una renovación falla), así un turno largo nunca vence. Si el lease se pierde
/// igual (otro proceso lo recuperó), el turno se cancela y el job no se cierra: ya es de otro. Completar y fallar
/// solo tocan el job si sigue a nombre de este worker. Si el turno terminó bien, el job nunca vuelve a la cola: se
/// marca completo aunque el apagado ya empezó y, si la base no responde, queda pendiente en memoria hasta que
/// <see cref="FlushPendingAsync"/> lo logre (el reaper lo llama antes de recuperar leases). Un fallo que no se pudo
/// registrar queda pendiente igual.
/// </summary>
public sealed class AgentJobRunner {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<Guid, PendingSettlement> _pending = new();

    public AgentJobRunner(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger logger) {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public int CompletionAttempts { get; init; } = 3;

    public TimeSpan CompletionRetryDelay { get; init; } = TimeSpan.FromSeconds(2);

    /// <summary>Cuánto puede tardar en cerrarse un job que ya terminó, aunque el apagado haya empezado.</summary>
    public TimeSpan SettleTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Espera tras una renovación fallida; nunca más que el intervalo normal.</summary>
    public TimeSpan RenewalRetryDelay { get; init; } = TimeSpan.FromSeconds(10);

    public IReadOnlyCollection<Guid> PendingCompletions => _pending.Where(p => p.Value.Error == null).Select(p => p.Key).ToList();

    public IReadOnlyCollection<Guid> PendingFailures => _pending.Where(p => p.Value.Error != null).Select(p => p.Key).ToList();

    public async Task RunAsync(ClaimedAgentJob job, string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken) {
        Exception? failure = null;
        var lease = new LeaseState();
        using(var turnCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
        using(var leaseCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken)) {
            var keepLease = KeepLeaseAsync(job.Id, workerId, leaseDuration, lease, turnCts, leaseCts.Token);
            try {
                using var scope = _scopeFactory.CreateScope();
                var chatAssistant = scope.ServiceProvider.GetRequiredService<IChatAssistantAppService>();
                await chatAssistant.HandleInboundAsync(job.Message, turnCts.Token);
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) {
                failure = ex;
            } finally {
                leaseCts.Cancel();
                await keepLease;
            }
        }

        if(lease.Lost) {
            _logger.LogWarning(failure, "Job {JobId}: se perdió el lease a mitad del turno; se cortó y no se cierra porque ya no es de {Worker}.", job.Id, workerId);
            return;
        }

        if(failure == null) {
            await CompleteAsync(job.Id, workerId);
            return;
        }

        _logger.LogError(failure, "Job {JobId} falló (intento {Attempt}/{MaxAttempts}) canal={Channel}",
            job.Id, job.Attempts, job.MaxAttempts, job.Message.Channel);
        await FailAsync(job.Id, workerId, GetFullErrorMessage(failure), cancellationToken);
    }

    /// <summary>Cierra los jobs que terminaron pero no se pudieron marcar. True si no queda ninguno pendiente.</summary>
    public async Task<bool> FlushPendingAsync(CancellationToken cancellationToken) {
        foreach(var (jobId, pending) in _pending) {
            try {
                var owned = await QueryQueueAsync(queue => pending.Error == null
                    ? queue.CompleteAsync(jobId, pending.WorkerId, cancellationToken)
                    : queue.FailAsync(jobId, pending.WorkerId, pending.Error, cancellationToken));
                _pending.TryRemove(jobId, out _);
                _logger.LogInformation("Job {JobId} cerrado en un reintento{Note}.", jobId, owned ? string.Empty : " (ya no era de este worker)");
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                throw;
            } catch(Exception ex) {
                _logger.LogWarning(ex, "Job {JobId} sigue sin poder cerrarse.", jobId);
            }
        }

        return _pending.IsEmpty;
    }

    private async Task KeepLeaseAsync(
        Guid jobId,
        string workerId,
        TimeSpan leaseDuration,
        LeaseState lease,
        CancellationTokenSource turnCts,
        CancellationToken cancellationToken) {
        var interval = leaseDuration / 3;
        var wait = interval;
        try {
            while(true) {
                await Task.Delay(wait, _timeProvider, cancellationToken);
                try {
                    var renewed = await QueryQueueAsync(queue => queue.RenewLeaseAsync(jobId, workerId, leaseDuration, cancellationToken));
                    if(!renewed) {
                        _logger.LogWarning("Job {JobId}: el lease ya no es de {Worker}; se corta el turno.", jobId, workerId);
                        lease.Lost = true;
                        await turnCts.CancelAsync();
                        return;
                    }

                    wait = interval;
                } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                    return;
                } catch(Exception ex) {
                    wait = RenewalRetryDelay < interval ? RenewalRetryDelay : interval;
                    _logger.LogWarning(ex, "Job {JobId}: no se pudo renovar el lease; se reintenta en {Seconds}s.", jobId, wait.TotalSeconds);
                }
            }
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
        }
    }

    private async Task CompleteAsync(Guid jobId, string workerId) {
        using var settleCts = new CancellationTokenSource(SettleTimeout, _timeProvider);
        var cancellationToken = settleCts.Token;
        for(var attempt = 1; ; attempt++) {
            try {
                if(!await QueryQueueAsync(queue => queue.CompleteAsync(jobId, workerId, cancellationToken))) {
                    _logger.LogWarning("Job {JobId} terminó bien pero ya no estaba a nombre de {Worker}; no se marca.", jobId, workerId);
                }

                return;
            } catch(Exception ex) when(attempt < CompletionAttempts && !cancellationToken.IsCancellationRequested) {
                _logger.LogWarning(ex, "Job {JobId} terminó bien pero no se pudo marcar completo (intento {Attempt}); se reintenta.", jobId, attempt);
                try {
                    await Task.Delay(CompletionRetryDelay, _timeProvider, cancellationToken);
                } catch(OperationCanceledException) {
                }
            } catch(Exception ex) {
                _pending[jobId] = new PendingSettlement(workerId, null);
                _logger.LogError(ex, "Job {JobId} terminó bien pero no se pudo marcar completo; queda pendiente para no repetirlo.", jobId);
                return;
            }
        }
    }

    private async Task FailAsync(Guid jobId, string workerId, string error, CancellationToken cancellationToken) {
        try {
            await QueryQueueAsync(queue => queue.FailAsync(jobId, workerId, error, cancellationToken));
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        } catch(Exception ex) {
            _pending[jobId] = new PendingSettlement(workerId, error);
            _logger.LogError(ex, "Job {JobId}: no se pudo registrar el fallo; queda pendiente.", jobId);
        }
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

    private sealed class LeaseState {
        public volatile bool Lost;
    }

    private sealed record PendingSettlement(string WorkerId, string? Error);
}
