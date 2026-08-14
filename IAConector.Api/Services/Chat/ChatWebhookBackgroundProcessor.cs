using IAConector.Application.Modules.ChatAssistant;
using Maxxa.Shared.Abstractions.Chat.Models;

namespace IAConector.Api.Services.Chat;

public sealed class ChatWebhookBackgroundProcessor {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ChatWebhookBackgroundProcessor> _logger;

    public ChatWebhookBackgroundProcessor(IServiceScopeFactory scopeFactory, ILogger<ChatWebhookBackgroundProcessor> logger) {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public void Enqueue(InboundChatMessage message) {
        _ = Task.Run(async () => {
            try {
                using var scope = _scopeFactory.CreateScope();
                var appService = scope.ServiceProvider.GetRequiredService<IChatAssistantAppService>();
                await appService.HandleInboundAsync(message);
            } catch(Exception ex) {
                _logger.LogError(ex, "Background chat processing failed for message {MessageId}", message.MessageId);
            }
        });
    }
}
