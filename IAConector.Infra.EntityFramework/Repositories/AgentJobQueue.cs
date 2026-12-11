using System.Text.Json;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework.Repositories;

/// <summary>
/// Cola durable sobre <c>agent_jobs</c>. SQLite admite un solo escritor: el claim corre en una transacción
/// <c>BEGIN IMMEDIATE</c>, que toma el candado de escritura antes de leer, así que dos workers que compiten nunca se
/// llevan el mismo job (el segundo espera su turno y ya no lo ve en cola).
/// Solo se toma el job más viejo de una conversación (un chat o un tema) que no tenga otro corriendo:
/// conversaciones distintas avanzan en paralelo y dentro de una misma se respeta el orden.
/// </summary>
public sealed class AgentJobQueue : IAgentJobQueue {

    private static readonly JsonSerializerOptions _jsonOptions = new() {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly IAConectorDbContext _dbContext;

    public AgentJobQueue(IAConectorDbContext dbContext) {
        _dbContext = dbContext;
    }

    public async Task<Guid> EnqueueAsync(InboundChatMessage message, int maxAttempts = 3, CancellationToken cancellationToken = default) {
        var job = new AgentJob {
            Id = Guid.NewGuid(),
            Channel = message.Channel.ToString(),
            ConversationId = message.ConversationId,
            SenderId = message.Sender.Id,
            PayloadJson = JsonSerializer.Serialize(message, _jsonOptions),
            Status = AgentJobStatus.Queued,
            MaxAttempts = maxAttempts <= 0 ? 3 : maxAttempts,
            CreatedAt = DateTime.UtcNow
        };

        _dbContext.Set<AgentJob>().Add(job);
        await _dbContext.SaveChangesAsync(cancellationToken);
        return job.Id;
    }

    public async Task<ClaimedAgentJob?> ClaimNextAsync(string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default) {
        var job = await ClaimOldestAvailableAsync(workerId, leaseDuration, cancellationToken);
        if(job == null) {
            return null;
        }

        InboundChatMessage message;
        try {
            message = JsonSerializer.Deserialize<InboundChatMessage>(job.PayloadJson, _jsonOptions)
                ?? throw new InvalidOperationException("El payload deserializó a null.");
        } catch(Exception ex) {
            // Un payload corrupto no debe trabar la cola reintentando indefinidamente lo mismo.
            await FailAsync(job.Id, workerId, $"Payload ilegible: {ex.Message}", cancellationToken);
            return null;
        }

        return new ClaimedAgentJob {
            Id = job.Id,
            Message = message,
            Attempts = job.Attempts,
            MaxAttempts = job.MaxAttempts
        };
    }

    public async Task<bool> RenewLeaseAsync(Guid jobId, string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default) {
        var lockedUntil = DateTime.UtcNow + leaseDuration;
        var renewed = await OwnedBy(jobId, workerId).ExecuteUpdateAsync(set => set.SetProperty(j => j.LockedUntil, lockedUntil), cancellationToken);
        return renewed > 0;
    }

    public async Task<bool> CompleteAsync(Guid jobId, string workerId, CancellationToken cancellationToken = default) {
        var now = DateTime.UtcNow;
        var updated = await OwnedBy(jobId, workerId).ExecuteUpdateAsync(set => set
            .SetProperty(j => j.Status, AgentJobStatus.Completed)
            .SetProperty(j => j.LockedBy, (string?)null)
            .SetProperty(j => j.LockedUntil, (DateTime?)null)
            .SetProperty(j => j.CompletedAt, now), cancellationToken);
        return updated > 0;
    }

    public async Task<bool> FailAsync(Guid jobId, string workerId, string error, CancellationToken cancellationToken = default) {
        var now = DateTime.UtcNow;

        // Un solo UPDATE decide requeue vs. failed final según attempts/max_attempts ya persistidos,
        // sin round-trip previo de lectura.
        var updated = await OwnedBy(jobId, workerId).ExecuteUpdateAsync(set => set
            .SetProperty(j => j.Status, j => j.Attempts < j.MaxAttempts ? AgentJobStatus.Queued : AgentJobStatus.Failed)
            .SetProperty(j => j.LockedBy, (string?)null)
            .SetProperty(j => j.LockedUntil, (DateTime?)null)
            .SetProperty(j => j.Error, error)
            .SetProperty(j => j.CompletedAt, j => j.Attempts < j.MaxAttempts ? null : now), cancellationToken);
        return updated > 0;
    }

    public async Task<int> ReapExpiredLeasesAsync(string exceptLockedByPrefix, CancellationToken cancellationToken = default) {
        var now = DateTime.UtcNow;

        // Worker caído a mitad de proceso: el job queda "running" con un lease vencido.
        // Con reintentos disponibles vuelve a la cola; si no, se cierra como fallido.
        var expired = _dbContext.Set<AgentJob>().Where(j => j.Status == AgentJobStatus.Running
            && j.LockedUntil != null && j.LockedUntil < now
            && (j.LockedBy == null || !j.LockedBy.StartsWith(exceptLockedByPrefix)));

        var requeued = await expired.Where(j => j.Attempts < j.MaxAttempts).ExecuteUpdateAsync(set => set
            .SetProperty(j => j.Status, AgentJobStatus.Queued)
            .SetProperty(j => j.LockedBy, (string?)null)
            .SetProperty(j => j.LockedUntil, (DateTime?)null), cancellationToken);

        var failed = await expired.Where(j => j.Attempts >= j.MaxAttempts).ExecuteUpdateAsync(set => set
            .SetProperty(j => j.Status, AgentJobStatus.Failed)
            .SetProperty(j => j.LockedBy, (string?)null)
            .SetProperty(j => j.LockedUntil, (DateTime?)null)
            .SetProperty(j => j.Error, j => j.Error ?? "Se agotaron los reintentos tras un lease vencido (worker caído).")
            .SetProperty(j => j.CompletedAt, now), cancellationToken);

        return requeued + failed;
    }

    public async Task<int> RecoverOrphansAsync(string machinePrefix, string currentProcessPrefix, CancellationToken cancellationToken = default) {
        var now = DateTime.UtcNow;

        return await _dbContext.Set<AgentJob>()
            .Where(j => j.Status == AgentJobStatus.Running
                && j.LockedBy != null && j.LockedBy.StartsWith(machinePrefix) && !j.LockedBy.StartsWith(currentProcessPrefix))
            .ExecuteUpdateAsync(set => set
                .SetProperty(j => j.Status, j => j.Attempts < j.MaxAttempts ? AgentJobStatus.Queued : AgentJobStatus.Failed)
                .SetProperty(j => j.LockedBy, (string?)null)
                .SetProperty(j => j.LockedUntil, (DateTime?)null)
                .SetProperty(j => j.Error, j => j.Attempts < j.MaxAttempts ? j.Error : j.Error ?? "Se agotaron los reintentos tras un reinicio a mitad de proceso.")
                .SetProperty(j => j.CompletedAt, j => j.Attempts < j.MaxAttempts ? null : now), cancellationToken);
    }

    private async Task<AgentJob?> ClaimOldestAvailableAsync(string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken) {
        var now = DateTime.UtcNow;
        var lockedUntil = now + leaseDuration;
        var jobs = _dbContext.Set<AgentJob>();

        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);
        var candidateId = await jobs
            .Where(j => j.Status == AgentJobStatus.Queued
                && !jobs.Any(r => r.Status == AgentJobStatus.Running && r.Channel == j.Channel && r.ConversationId == j.ConversationId)
                && !jobs.Any(o => o.Status == AgentJobStatus.Queued && o.Channel == j.Channel && o.ConversationId == j.ConversationId && o.CreatedAt < j.CreatedAt))
            .OrderBy(j => j.CreatedAt)
            .Select(j => (Guid?)j.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if(candidateId is not { } id) {
            return null;
        }

        await jobs.Where(j => j.Id == id).ExecuteUpdateAsync(set => set
            .SetProperty(j => j.Status, AgentJobStatus.Running)
            .SetProperty(j => j.LockedBy, workerId)
            .SetProperty(j => j.LockedUntil, lockedUntil)
            .SetProperty(j => j.StartedAt, j => j.StartedAt ?? now)
            .SetProperty(j => j.Attempts, j => j.Attempts + 1), cancellationToken);
        var job = await jobs.AsNoTracking().FirstAsync(j => j.Id == id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return job;
    }

    private IQueryable<AgentJob> OwnedBy(Guid jobId, string workerId) {
        return _dbContext.Set<AgentJob>().Where(j => j.Id == jobId && j.Status == AgentJobStatus.Running && j.LockedBy == workerId);
    }
}
