using IAConector.Abstractions.Persistence;
using IAConector.Domain.Tools;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework.Repositories;

public sealed class DataRetentionStore : IDataRetentionStore {

    private readonly IAConectorDbContext _dbContext;

    public DataRetentionStore(IAConectorDbContext dbContext) {
        _dbContext = dbContext;
    }

    public async Task<DataRetentionResult> PurgeOlderThanAsync(DateTime cutoffUtc, DateTime pendingCutoffUtc, CancellationToken cancellationToken = default) {
        await using var transaction = await _dbContext.Database.BeginTransactionAsync(cancellationToken);

        var finishedSessions = _dbContext.AgentSessions.Where(x => x.Status != AgentSessionStatus.Active && (x.ClosedAt ?? x.LastActivityAt ?? x.CreatedAt) < cutoffUtc);
        var result = new DataRetentionResult(
            ChatInteractions: await _dbContext.ChatInteractions.Where(x => x.CreatedAt < cutoffUtc).ExecuteDeleteAsync(cancellationToken),
            AgentMessages: await _dbContext.AgentMessages.Where(x => finishedSessions.Any(s => s.Id == x.SessionId)).ExecuteDeleteAsync(cancellationToken),
            AgentSessions: await finishedSessions.ExecuteDeleteAsync(cancellationToken),
            AgentJobs: await _dbContext.AgentJobs
                .Where(x => (x.Status == AgentJobStatus.Completed || x.Status == AgentJobStatus.Failed) && (x.CompletedAt ?? x.CreatedAt) < cutoffUtc)
                .ExecuteDeleteAsync(cancellationToken),
            ToolExecutionAudits: await _dbContext.ToolExecutionAudits.Where(x => x.CreatedAt < cutoffUtc).ExecuteDeleteAsync(cancellationToken),
            HerdrDelegations: await _dbContext.HerdrDelegations.Where(x => x.EndedAt != null && x.EndedAt < cutoffUtc).ExecuteDeleteAsync(cancellationToken),
            PendingIdentities: await _dbContext.ChatIdentities
                .Where(x => x.Status == ChatIdentityStatus.Pending && x.PrincipalId == null && x.CreatedAt < pendingCutoffUtc)
                .ExecuteDeleteAsync(cancellationToken));

        await transaction.CommitAsync(cancellationToken);
        return result;
    }
}
