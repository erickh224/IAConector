namespace IAConector.Abstractions.Persistence;

public sealed record DataRetentionResult(int ChatInteractions, int AgentMessages, int AgentSessions, int AgentJobs, int ToolExecutionAudits, int HerdrDelegations, int PendingIdentities = 0) {
    public int Total => ChatInteractions + AgentMessages + AgentSessions + AgentJobs + ToolExecutionAudits + HerdrDelegations + PendingIdentities;
}

public interface IDataRetentionStore {
    Task<DataRetentionResult> PurgeOlderThanAsync(DateTime cutoffUtc, DateTime pendingCutoffUtc, CancellationToken cancellationToken = default);
}
