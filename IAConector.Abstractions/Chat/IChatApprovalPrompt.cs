namespace IAConector.Abstractions.Chat;

public interface IChatApprovalPrompt {
    ChatChannel Channel { get; }

    Task SendAsync(string conversationId, Guid approvalId, string toolName, string argumentsSummary, CancellationToken cancellationToken = default);
}
