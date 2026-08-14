using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using Maxxa.Shared.Abstractions.Chat.Models;
using Maxxa.Shared.Abstractions.Persistence;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatAssistant;

internal class ChatAssistantManager : IChatAssistantManager {

    private readonly IUnitOfWork _unitOfWork;
    private readonly ChatAssistantOptions _options;

    public ChatAssistantManager(IUnitOfWork unitOfWork, IOptions<ChatAssistantOptions> options) {
        _unitOfWork = unitOfWork;
        _options = options.Value;
    }

    public bool ShouldProcess(InboundChatMessage message) {
        if(message.IsBotMentioned) {
            return true;
        }

        if(string.IsNullOrWhiteSpace(message.Text)) {
            return message.Attachments.Count > 0;
        }

        var text = message.Text;
        return _options.TriggerKeywords.Any(keyword =>
            text.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<Guid> CreateInteractionRecordAsync(InboundChatMessage message, ChatAccessDecision access, CancellationToken cancellationToken = default) {
        var interaction = BuildInteraction(message, access, "processing");
        await _unitOfWork.Repository<ChatInteraction>().AddAsync(interaction, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return interaction.Id;
    }

    public async Task RecordDeniedAccessAsync(InboundChatMessage message, ChatAccessDecision access, CancellationToken cancellationToken = default) {
        var interaction = BuildInteraction(message, access, "denied");
        interaction.ErrorMessage = access.Reason;
        await _unitOfWork.Repository<ChatInteraction>().AddAsync(interaction, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static ChatInteraction BuildInteraction(InboundChatMessage message, ChatAccessDecision access, string status) {
        return new ChatInteraction {
            Id = Guid.NewGuid(),
            Channel = message.Channel.ToString(),
            ConversationId = message.ConversationId,
            SenderId = message.Sender.Id,
            InboundText = message.Text,
            Status = status,
            Authorized = access.Allowed,
            AccessOutcome = access.Outcome,
            SenderRole = access.Role,
            PrincipalId = access.PrincipalId,
            CreatedAt = DateTime.UtcNow
        };
    }

    public async Task MarkCompletedAsync(Guid interactionId, string outboundText, string model, int inputTokens, int outputTokens, int? extractedTextLength, string? attachmentMime, CancellationToken cancellationToken = default) {
        var interaction = await _unitOfWork.Repository<ChatInteraction>().GetByIdAsync(interactionId)
            ?? throw new InvalidOperationException($"Chat interaction {interactionId} not found.");

        interaction.OutboundText = outboundText;
        interaction.ClaudeModel = model;
        interaction.TokensInput = inputTokens;
        interaction.TokensOutput = outputTokens;
        interaction.ExtractedTextLength = extractedTextLength;
        interaction.AttachmentMime = attachmentMime;
        interaction.Status = "completed";
        interaction.ErrorMessage = null;

        await _unitOfWork.Repository<ChatInteraction>().UpdateAsync(interaction, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task MarkFailedAsync(Guid interactionId, string errorMessage, CancellationToken cancellationToken = default) {
        var interaction = await _unitOfWork.Repository<ChatInteraction>().GetByIdAsync(interactionId)
            ?? throw new InvalidOperationException($"Chat interaction {interactionId} not found.");

        interaction.Status = "failed";
        interaction.ErrorMessage = errorMessage;

        await _unitOfWork.Repository<ChatInteraction>().UpdateAsync(interaction, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
