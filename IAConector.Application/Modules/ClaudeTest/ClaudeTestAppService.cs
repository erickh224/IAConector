using IAConector.Application.Exceptions;
using IAConector.Application.Modules.ClaudeTest.Dtos;
using IAConector.Application.Options;
using Maxxa.Shared.Abstractions.Ai;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ClaudeTest;

internal class ClaudeTestAppService : IClaudeTestAppService {

    private readonly IClaudeClient _claudeClient;
    private readonly ChatAssistantOptions _chatOptions;

    public ClaudeTestAppService(IClaudeClient claudeClient, IOptions<ChatAssistantOptions> chatOptions) {
        _claudeClient = claudeClient;
        _chatOptions = chatOptions.Value;
    }

    public async Task<TestClaudeResponseDto> AskAsync(TestClaudeRequestDto request, CancellationToken cancellationToken = default) {
        if(string.IsNullOrWhiteSpace(request.Prompt)) {
            throw new CustomFriendlyException("El campo prompt es obligatorio.");
        }

        var response = await _claudeClient.CompleteAsync(new ClaudeRequest {
            SystemPrompt = request.SystemPrompt ?? _chatOptions.SystemPrompt,
            MaxTokens = request.MaxTokens ?? 1024,
            Messages = [ClaudeMessage.FromText(ClaudeRoles.User, request.Prompt)]
        }, cancellationToken);

        return new TestClaudeResponseDto {
            Text = response.Text,
            Model = response.Model,
            TokensInput = response.InputTokens,
            TokensOutput = response.OutputTokens
        };
    }
}
