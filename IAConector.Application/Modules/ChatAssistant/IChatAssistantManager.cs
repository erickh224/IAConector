using IAConector.Application.Modules.Identity.Dtos;
using Maxxa.Shared.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.ChatAssistant;

public interface IChatAssistantManager {
    bool ShouldProcess(InboundChatMessage message);
    Task<Guid> CreateInteractionRecordAsync(InboundChatMessage message, ChatAccessDecision access, CancellationToken cancellationToken = default);

    /// <summary>Deja rastro de un mensaje rechazado por control de acceso. No llega al modelo.</summary>
    Task RecordDeniedAccessAsync(InboundChatMessage message, ChatAccessDecision access, CancellationToken cancellationToken = default);

    Task MarkCompletedAsync(Guid interactionId, string outboundText, string model, int inputTokens, int outputTokens, int? extractedTextLength, string? attachmentMime, CancellationToken cancellationToken = default);
    Task MarkFailedAsync(Guid interactionId, string errorMessage, CancellationToken cancellationToken = default);
}
