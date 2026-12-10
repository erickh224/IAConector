using System.Text.Json;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework.Repositories;

/// <summary>
/// Cola durable sobre <c>api.agent_jobs</c>. El claim usa <c>UPDATE ... RETURNING</c> con
/// <c>FOR UPDATE SKIP LOCKED</c> en una sola sentencia: dos workers que compiten nunca se
/// llevan el mismo job, y el que está bloqueado por otra transacción se salta en vez de esperar.
/// Solo se toma el job más viejo de una conversación (un chat o un tema) que no tenga otro corriendo:
/// conversaciones distintas avanzan en paralelo y dentro de una misma se respeta el orden.
/// </summary>
public sealed class AgentJobQueue : IAgentJobQueue {

    private static readonly JsonSerializerOptions _jsonOptions = new() {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
    };

    private readonly PosgreSqlDbContext _dbContext;

    public AgentJobQueue(PosgreSqlDbContext dbContext) {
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
        var now = DateTime.UtcNow;
        var lockedUntil = now + leaseDuration;

        // FromSqlRaw sobre un UPDATE ... RETURNING: EF mapea las columnas devueltas al tipo
        // igual que si fuera un SELECT. No se puede componer más LINQ sobre esto (ToListAsync
        // como operador terminal).
        var claimed = await _dbContext.Set<AgentJob>()
            .FromSqlInterpolated($@"
                UPDATE api.agent_jobs
                SET status = {AgentJobStatus.Running},
                    locked_by = {workerId},
                    locked_until = {lockedUntil},
                    started_at = COALESCE(started_at, {now}),
                    attempts = attempts + 1
                WHERE id = (
                    SELECT j.id FROM api.agent_jobs j
                    WHERE j.status = {AgentJobStatus.Queued}
                      AND NOT EXISTS (
                          SELECT 1 FROM api.agent_jobs r
                          WHERE r.status = {AgentJobStatus.Running}
                            AND r.channel = j.channel AND r.conversation_id = j.conversation_id)
                      AND NOT EXISTS (
                          SELECT 1 FROM api.agent_jobs o
                          WHERE o.status = {AgentJobStatus.Queued}
                            AND o.channel = j.channel AND o.conversation_id = j.conversation_id
                            AND o.created_at < j.created_at)
                    ORDER BY j.created_at ASC
                    LIMIT 1
                    FOR UPDATE SKIP LOCKED
                )
                RETURNING *;
            ")
            .ToListAsync(cancellationToken);

        var job = claimed.FirstOrDefault();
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
        var renewed = await _dbContext.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE api.agent_jobs
            SET locked_until = {lockedUntil}
            WHERE id = {jobId}
              AND status = {AgentJobStatus.Running}
              AND locked_by = {workerId};
        ", cancellationToken);
        return renewed > 0;
    }

    public async Task<bool> CompleteAsync(Guid jobId, string workerId, CancellationToken cancellationToken = default) {
        var now = DateTime.UtcNow;
        var updated = await _dbContext.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE api.agent_jobs
            SET status = {AgentJobStatus.Completed},
                locked_by = NULL,
                locked_until = NULL,
                completed_at = {now}
            WHERE id = {jobId}
              AND status = {AgentJobStatus.Running}
              AND locked_by = {workerId};
        ", cancellationToken);
        return updated > 0;
    }

    public async Task<bool> FailAsync(Guid jobId, string workerId, string error, CancellationToken cancellationToken = default) {
        var now = DateTime.UtcNow;

        // Un solo UPDATE decide requeue vs. failed final según attempts/max_attempts ya persistidos,
        // sin round-trip previo de lectura.
        var updated = await _dbContext.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE api.agent_jobs
            SET status = CASE WHEN attempts < max_attempts THEN {AgentJobStatus.Queued} ELSE {AgentJobStatus.Failed} END,
                locked_by = NULL,
                locked_until = NULL,
                error = {error},
                completed_at = CASE WHEN attempts < max_attempts THEN NULL ELSE {now} END
            WHERE id = {jobId}
              AND status = {AgentJobStatus.Running}
              AND locked_by = {workerId};
        ", cancellationToken);
        return updated > 0;
    }

    public async Task<int> ReapExpiredLeasesAsync(string exceptLockedByPrefix, CancellationToken cancellationToken = default) {
        var now = DateTime.UtcNow;
        var exceptPattern = exceptLockedByPrefix + "%";

        // Worker caído a mitad de proceso: el job queda "running" con un lease vencido.
        // Con reintentos disponibles vuelve a la cola; si no, se cierra como fallido.
        var requeued = await _dbContext.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE api.agent_jobs
            SET status = {AgentJobStatus.Queued}, locked_by = NULL, locked_until = NULL
            WHERE status = {AgentJobStatus.Running}
              AND locked_until IS NOT NULL AND locked_until < {now}
              AND (locked_by IS NULL OR locked_by NOT LIKE {exceptPattern})
              AND attempts < max_attempts;
        ", cancellationToken);

        var failed = await _dbContext.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE api.agent_jobs
            SET status = {AgentJobStatus.Failed}, locked_by = NULL, locked_until = NULL,
                error = COALESCE(error, 'Se agotaron los reintentos tras un lease vencido (worker caído).'),
                completed_at = {now}
            WHERE status = {AgentJobStatus.Running}
              AND locked_until IS NOT NULL AND locked_until < {now}
              AND (locked_by IS NULL OR locked_by NOT LIKE {exceptPattern})
              AND attempts >= max_attempts;
        ", cancellationToken);

        return requeued + failed;
    }

    public async Task<int> RecoverOrphansAsync(string machinePrefix, string currentProcessPrefix, CancellationToken cancellationToken = default) {
        var now = DateTime.UtcNow;
        var machinePattern = machinePrefix + "%";
        var currentPattern = currentProcessPrefix + "%";

        return await _dbContext.Database.ExecuteSqlInterpolatedAsync($@"
            UPDATE api.agent_jobs
            SET status = CASE WHEN attempts < max_attempts THEN {AgentJobStatus.Queued} ELSE {AgentJobStatus.Failed} END,
                locked_by = NULL,
                locked_until = NULL,
                error = CASE WHEN attempts < max_attempts THEN error
                             ELSE COALESCE(error, 'Se agotaron los reintentos tras un reinicio a mitad de proceso.') END,
                completed_at = CASE WHEN attempts < max_attempts THEN NULL ELSE {now} END
            WHERE status = {AgentJobStatus.Running}
              AND locked_by LIKE {machinePattern}
              AND locked_by NOT LIKE {currentPattern};
        ", cancellationToken);
    }
}
