namespace IAConector.Abstractions.Persistence;

public sealed record DataRetentionResult(int ChatInteractions, int AgentMessages, int AgentSessions, int AgentJobs, int ToolExecutionAudits, int DataLogs, int HerdrDelegations) {
    public int Total => ChatInteractions + AgentMessages + AgentSessions + AgentJobs + ToolExecutionAudits + DataLogs + HerdrDelegations;
}

public interface IDataRetentionStore {
    Task<DataRetentionResult> PurgeOlderThanAsync(DateTime cutoffUtc, CancellationToken cancellationToken = default);
}
