using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using Maxxa.Shared.Abstractions.Chat;
using Maxxa.Shared.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.SessionTopics;

internal sealed class HerdrNotificationRouter : IHerdrNotificationRouter {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly IOptionsMonitor<ChatAccessOptions> _accessOptions;
    private readonly ILogger<HerdrNotificationRouter> _logger;

    public HerdrNotificationRouter(
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        IOptionsMonitor<ChatAccessOptions> accessOptions,
        ILogger<HerdrNotificationRouter> logger) {
        _scopeFactory = scopeFactory;
        _forumOptions = forumOptions;
        _accessOptions = accessOptions;
        _logger = logger;
    }

    public bool CanNotify => _forumOptions.CurrentValue.IsForumEnabled || Owners().Count > 0;

    public async Task<IReadOnlyList<ChatRecipient>> ResolveAsync(HerdrSession session, CancellationToken cancellationToken = default) {
        var forum = _forumOptions.CurrentValue;
        if(forum.IsForumEnabled) {
            var chatId = forum.ForumChatId.Trim();
            try {
                using var scope = _scopeFactory.CreateScope();
                var link = await scope.ServiceProvider.GetRequiredService<ISessionTopicMap>()
                    .FindByPaneAsync(ChatChannel.Telegram.ToString(), chatId, session.Agent.PaneId, cancellationToken);
                if(link is { IsOpen: true }) {
                    return [new ChatRecipient(ChatChannel.Telegram, new ChatAddress(chatId, link.ThreadId).ToString())];
                }
            } catch(Exception ex) when(ex is not OperationCanceledException) {
                _logger.LogWarning(ex, "No se pudo buscar el tema de la sesión {PaneId}; el aviso va por privado.", session.Agent.PaneId);
            }
        }

        return Owners();
    }

    public bool IsOwner(ChatChannel channel, string userId) {
        return Owners().Any(owner => owner.Channel == channel && string.Equals(owner.ConversationId, userId.Trim(), StringComparison.Ordinal));
    }

    /// <summary>El chat privado de cada owner: en Telegram y WhatsApp el id de la conversación 1:1 es el del usuario.</summary>
    private List<ChatRecipient> Owners() {
        return _accessOptions.CurrentValue.Owners
            .Where(o => !string.IsNullOrWhiteSpace(o.ExternalUserId))
            .Select(o => (Ok: Enum.TryParse<ChatChannel>(o.Channel?.Trim(), true, out var channel), Channel: channel, Id: o.ExternalUserId.Trim()))
            .Where(o => o.Ok)
            .Select(o => new ChatRecipient(o.Channel, o.Id))
            .Distinct()
            .ToList();
    }
}
