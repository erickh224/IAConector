namespace Maxxa.Shared.Abstractions.Chat.Models;

public sealed class InboundWebhookResult {
    public bool IsVerificationChallenge { get; init; }
    public string? VerificationChallenge { get; init; }
    public bool IsValid { get; init; } = true;
    public string? ErrorMessage { get; init; }
    public IReadOnlyList<InboundChatMessage> Messages { get; init; } = [];
    public OutboundChatMessage? SynchronousReply { get; init; }
}
