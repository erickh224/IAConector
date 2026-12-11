using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.SessionTopics;

internal sealed class HerdrNotificationRouter : IHerdrNotificationRouter {

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHerdrTopicSynchronizer _topics;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly IOptionsMonitor<ChatAccessOptions> _accessOptions;
    private readonly ILogger<HerdrNotificationRouter> _logger;

    public HerdrNotificationRouter(
        IServiceScopeFactory scopeFactory,
        IHerdrTopicSynchronizer topics,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        IOptionsMonitor<ChatAccessOptions> accessOptions,
        ILogger<HerdrNotificationRouter> logger) {
        _scopeFactory = scopeFactory;
        _topics = topics;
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
                    .FindBySessionAsync(ChatChannel.Telegram.ToString(), chatId, session.Agent.TerminalId, session.Agent.PaneId, cancellationToken);
                switch(link?.State) {
                    case SessionTopicState.Open:
                        return [Topic(new ChatAddress(chatId, link.ThreadId))];
                    case SessionTopicState.Silenced:
                        return [];
                    case SessionTopicState.DeletedByUser:
                        var recreated = await _topics.RecoverDeletedTopicAsync(session, cancellationToken);
                        return recreated is { } address ? [Topic(address)] : [];
                }
            } catch(Exception ex) when(ex is not OperationCanceledException) {
                _logger.LogWarning(ex, "No se pudo buscar el tema de la sesión {PaneId}; el aviso va por privado.", session.Agent.PaneId);
            }
        }

        return Owners();
    }

    /// <summary>El envío al tema falló porque ya no existe: lo recrea una vez o, si ya se recreó, silencia la sesión.</summary>
    public async Task<ChatRecipient?> ReplaceMissingTopicAsync(HerdrSession session, CancellationToken cancellationToken = default) {
        var recreated = await _topics.RecoverDeletedTopicAsync(session, cancellationToken);
        return recreated is { } address ? Topic(address) : null;
    }

    public bool IsOwner(ChatChannel channel, string userId) {
        return Owners().Any(owner => owner.Channel == channel && string.Equals(owner.ConversationId, userId.Trim(), StringComparison.Ordinal));
    }

    public ChatRecipient? TopicOf(SessionTopicLink link) {
        var forum = _forumOptions.CurrentValue;
        return forum.IsForumEnabled && link.IsOpen ? Topic(new ChatAddress(forum.ForumChatId.Trim(), link.ThreadId)) : null;
    }

    private static ChatRecipient Topic(ChatAddress address) {
        return new ChatRecipient(ChatChannel.Telegram, address.ToString());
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
