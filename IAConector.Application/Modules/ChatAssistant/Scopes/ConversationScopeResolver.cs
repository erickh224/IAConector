using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatAssistant.Scopes;

/// <summary>Elige la estrategia por el tema de origen: el tema de una sesión acota a ella; todo lo demás es General.</summary>
internal sealed class ConversationScopeResolver : IConversationScopeResolver {

    private readonly ISessionTopicMap _topicMap;
    private readonly IHerdrSessionManager _sessions;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly ILogger<ConversationScopeResolver> _logger;

    public ConversationScopeResolver(
        ISessionTopicMap topicMap,
        IHerdrSessionManager sessions,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        ILogger<ConversationScopeResolver> logger) {
        _topicMap = topicMap;
        _sessions = sessions;
        _forumOptions = forumOptions;
        _logger = logger;
    }

    public async Task<IConversationScope> ResolveAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        if(message.Channel != ChatChannel.Telegram || message.ThreadId is not { } threadId) {
            return GeneralConversationScope.Instance;
        }

        var chatId = ChatAddress.Parse(message.ConversationId).ChatId;
        if(!_forumOptions.CurrentValue.IsForumChat(chatId)) {
            return GeneralConversationScope.Instance;
        }

        try {
            var link = await _topicMap.FindByThreadAsync(ChatChannel.Telegram.ToString(), chatId, threadId, cancellationToken);
            if(link == null) {
                return GeneralConversationScope.Instance;
            }

            if(!link.IsOpen) {
                return new SessionConversationScope(link.PaneId, link.TerminalId, link.Name, null, closed: true);
            }

            var session = await FindLiveSessionAsync(link, cancellationToken);
            return session == null
                ? new SessionConversationScope(link.PaneId, link.TerminalId, link.Name, null)
                : new SessionConversationScope(session.Agent.PaneId, session.Agent.TerminalId, session.DisplayName, session.Number);
        } catch(Exception ex) when(ex is not OperationCanceledException) {
            _logger.LogWarning(ex, "No se pudo resolver la sesión del tema {ThreadId}; se responde con la vista General.", threadId);
            return GeneralConversationScope.Instance;
        }
    }

    /// <summary>La sesión viva del tema: por su terminal; por pane solo si el tema se guardó sin terminal.</summary>
    private async Task<HerdrSession?> FindLiveSessionAsync(SessionTopicLink link, CancellationToken cancellationToken) {
        try {
            return await _sessions.FindAsync(link.Key, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "No se pudo listar las sesiones de herdr para el tema de {Session}.", link.Key);
            return null;
        }
    }
}
