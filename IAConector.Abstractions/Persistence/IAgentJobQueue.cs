using IAConector.Abstractions.Chat.Models;

namespace IAConector.Abstractions.Persistence;

public sealed class ClaimedAgentJob {
    public required Guid Id { get; init; }
    public required InboundChatMessage Message { get; init; }
    public required int Attempts { get; init; }
    public required int MaxAttempts { get; init; }
}

public interface IAgentJobQueue {
    Task<Guid> EnqueueAsync(InboundChatMessage message, int maxAttempts = 3, CancellationToken cancellationToken = default);

    Task<ClaimedAgentJob?> ClaimNextAsync(string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default);

    Task<bool> RenewLeaseAsync(Guid jobId, string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default);

    Task<bool> CompleteAsync(Guid jobId, string workerId, CancellationToken cancellationToken = default);

    Task<bool> FailAsync(Guid jobId, string workerId, string error, CancellationToken cancellationToken = default);

    Task<int> ReapExpiredLeasesAsync(string exceptLockedByPrefix, CancellationToken cancellationToken = default);

    Task<int> RecoverOrphansAsync(string machinePrefix, string currentProcessPrefix, CancellationToken cancellationToken = default);
}
