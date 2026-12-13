namespace IAConector.Abstractions.Persistence;

public sealed record DataRetentionResult(int AgentJobs, int HerdrDelegations, int PendingIdentities = 0) {
    public int Total => AgentJobs + HerdrDelegations + PendingIdentities;
}

public interface IDataRetentionStore {
    Task<DataRetentionResult> PurgeOlderThanAsync(DateTime cutoffUtc, DateTime pendingCutoffUtc, CancellationToken cancellationToken = default);
}
