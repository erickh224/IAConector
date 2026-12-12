namespace IAConector.Application.Services.Approvals;

public enum ApprovalDecision {
    Approved,
    Rejected,
    TimedOut,

    Unavailable
}

public interface IApprovalGate {
    Task<ApprovalDecision> RequestApprovalAsync(string channel, string conversationId, string toolName, string argumentsSummary, string? requesterId = null, CancellationToken cancellationToken = default);

    bool TryResolve(Guid approvalId, bool approved, string? fromUserId = null);
}
