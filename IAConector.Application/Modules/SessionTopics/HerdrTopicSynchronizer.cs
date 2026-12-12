using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.SessionTopics;

internal sealed class HerdrTopicSynchronizer : IHerdrTopicSynchronizer {

    private static readonly string _channel = ChatChannel.Telegram.ToString();

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEnumerable<IChatTopicGateway> _gateways;
    private readonly IOptionsMonitor<TelegramForumOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrTopicSynchronizer> _logger;
    private readonly Dictionary<long, (DateTimeOffset Since, int Cycles)> _missing = [];
    private readonly SemaphoreSlim _gate = new(1, 1);

    public HerdrTopicSynchronizer(
        IServiceScopeFactory scopeFactory,
        IEnumerable<IChatTopicGateway> gateways,
        IOptionsMonitor<TelegramForumOptions> options,
        TimeProvider timeProvider,
        ILogger<HerdrTopicSynchronizer> logger) {
        _scopeFactory = scopeFactory;
        _gateways = gateways;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<IReadOnlyList<HerdrSessionTopic>> SyncAsync(IReadOnlyList<HerdrSession> sessions, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        var gateway = Gateway();
        if(!options.IsForumEnabled || gateway == null) {
            return [];
        }

        var chatId = options.ForumChatId.Trim();
        await _gate.WaitAsync(cancellationToken);
        try {
            using var scope = _scopeFactory.CreateScope();
            var map = scope.ServiceProvider.GetRequiredService<ISessionTopicMap>();
            var links = await map.ListAsync(_channel, chatId, cancellationToken);
            var matches = SessionTopicMatcher.Match(sessions, links, session => HerdrTopicNamer.Name(session, options.WorkspaceNames));
            var claimed = new HashSet<long>();
            var topics = new List<HerdrSessionTopic>();

            foreach(var session in sessions) {
                var name = HerdrTopicNamer.Name(session, options.WorkspaceNames);
                var link = matches.GetValueOrDefault(session);
                try {
                    if(link != null) {
                        claimed.Add(link.ThreadId);
                        _missing.Remove(link.ThreadId);
                        if(HerdrTopicNamer.WorkspaceNameUnknown(session, options.WorkspaceNames)) {
                            name = link.Name;
                        }
                    }

                    var current = link == null ? null : link with { PaneId = session.Agent.PaneId, TerminalId = session.Agent.TerminalId };
                    var updated = await SyncPresentAsync(gateway, chatId, session, current, name, cancellationToken);
                    if(updated != link) {
                        await map.SaveAsync(_channel, chatId, updated, cancellationToken);
                    }

                    claimed.Add(updated.ThreadId);
                    topics.Add(new HerdrSessionTopic(session, updated));
                } catch(Exception ex) when(ex is not OperationCanceledException) {
                    _logger.LogWarning(ex, "No se pudo sincronizar el tema de la sesión {PaneId} ({Name}).", session.Agent.PaneId, name);
                }
            }

            if(sessions.Count == 0) {
                return topics;
            }

            var now = _timeProvider.GetUtcNow();
            foreach(var link in links.Where(l => l.State != SessionTopicState.Closed && !claimed.Contains(l.ThreadId))) {
                var missing = _missing[link.ThreadId] = _missing.TryGetValue(link.ThreadId, out var seen) ? (seen.Since, seen.Cycles + 1) : (now, 1);
                if(missing.Cycles < options.EffectiveMissingCyclesBeforeClose || now - missing.Since < options.EffectiveMissingTimeBeforeClose) {
                    continue;
                }

                try {
                    await RetireAsync(gateway, map, chatId, link, options.ForumOnSessionClosed, cancellationToken);
                    _missing.Remove(link.ThreadId);
                } catch(Exception ex) when(ex is not OperationCanceledException) {
                    _logger.LogWarning(ex, "No se pudo cerrar el tema {ThreadId} de la sesión {PaneId}.", link.ThreadId, link.PaneId);
                }
            }

            return topics;
        } finally {
            _gate.Release();
        }
    }

    public async Task<ChatAddress?> RecoverDeletedTopicAsync(HerdrSession session, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        var gateway = Gateway();
        if(!options.IsForumEnabled || gateway == null) {
            return null;
        }

        var chatId = options.ForumChatId.Trim();
        await _gate.WaitAsync(cancellationToken);
        try {
            using var scope = _scopeFactory.CreateScope();
            var map = scope.ServiceProvider.GetRequiredService<ISessionTopicMap>();
            var link = await map.FindBySessionAsync(_channel, chatId, session.Agent.TerminalId, session.Agent.PaneId, cancellationToken);
            if(link == null || link.State == SessionTopicState.Silenced) {
                return null;
            }

            if(link.State != SessionTopicState.DeletedByUser) {
                link = link.AsDeletedByUser();
                await map.SaveAsync(_channel, chatId, link, cancellationToken);
                if(link.State == SessionTopicState.Silenced) {
                    _logger.LogInformation("El tema de la sesión {PaneId} se borró otra vez: la sesión queda sin tema ni avisos hasta que se cierre.", link.PaneId);
                    return null;
                }
            }

            var name = HerdrTopicNamer.Name(session, options.WorkspaceNames);
            var threadId = await gateway.CreateTopicAsync(chatId, name, cancellationToken);
            await map.SaveAsync(_channel, chatId, new SessionTopicLink(session.Agent.PaneId, threadId, name, SessionTopicState.Open, RecreatedAfterDeletion: true, session.Agent.TerminalId), cancellationToken);
            _logger.LogInformation("Se recreó el tema borrado de la sesión {PaneId} por actividad nueva ({ThreadId}).", link.PaneId, threadId);
            return new ChatAddress(chatId, threadId);
        } finally {
            _gate.Release();
        }
    }

    public async Task<bool> ReserveForNewTabAsync(string paneId, long threadId, string name, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        if(!options.IsForumEnabled) {
            return false;
        }

        var chatId = options.ForumChatId.Trim();
        await _gate.WaitAsync(cancellationToken);
        try {
            using var scope = _scopeFactory.CreateScope();
            var map = scope.ServiceProvider.GetRequiredService<ISessionTopicMap>();
            if(await map.FindByThreadAsync(_channel, chatId, threadId, cancellationToken) != null) {
                return false;
            }

            await map.SaveAsync(_channel, chatId, new SessionTopicLink(paneId, threadId, name, SessionTopicState.Open), cancellationToken);
            _logger.LogInformation("El tema {ThreadId} queda reservado para la pestaña nueva {PaneId}.", threadId, paneId);
            return true;
        } finally {
            _gate.Release();
        }
    }

    public async Task ReleaseReservationAsync(long threadId, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        if(!options.IsForumEnabled) {
            return;
        }

        var chatId = options.ForumChatId.Trim();
        await _gate.WaitAsync(cancellationToken);
        try {
            using var scope = _scopeFactory.CreateScope();
            var map = scope.ServiceProvider.GetRequiredService<ISessionTopicMap>();
            var link = await map.FindByThreadAsync(_channel, chatId, threadId, cancellationToken);
            if(link is { TerminalId.Length: 0 }) {
                await map.RemoveAsync(_channel, chatId, link, cancellationToken);
                _missing.Remove(threadId);
            }
        } finally {
            _gate.Release();
        }
    }

    public async Task<bool> BindExistingAsync(HerdrSession session, long threadId, string name, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        var gateway = Gateway();
        if(!options.IsForumEnabled || gateway == null) {
            return false;
        }

        var chatId = options.ForumChatId.Trim();
        await _gate.WaitAsync(cancellationToken);
        try {
            using var scope = _scopeFactory.CreateScope();
            var map = scope.ServiceProvider.GetRequiredService<ISessionTopicMap>();
            var current = await map.FindBySessionAsync(_channel, chatId, session.Agent.TerminalId, session.Agent.PaneId, cancellationToken);
            if(current is { State: SessionTopicState.Open or SessionTopicState.Closed }
                || await map.FindByThreadAsync(_channel, chatId, threadId, cancellationToken) != null) {
                return false;
            }

            var link = new SessionTopicLink(session.Agent.PaneId, threadId, name, SessionTopicState.Open, TerminalId: session.Agent.TerminalId);
            if(!HerdrTopicNamer.WorkspaceNameUnknown(session, options.WorkspaceNames)) {
                try {
                    link = await RenameIfNeededAsync(gateway, chatId, link, HerdrTopicNamer.Name(session, options.WorkspaceNames), cancellationToken);
                } catch(ChatTopicNotFoundException) {
                    return false;
                } catch(Exception ex) when(ex is InvalidOperationException or HttpRequestException) {
                    _logger.LogWarning(ex, "No pude renombrar el tema {ThreadId} al vincularlo; lo intenta la próxima sincronización.", threadId);
                }
            }

            if(current != null) {
                await map.RemoveAsync(_channel, chatId, current, cancellationToken);
            }

            await map.SaveAsync(_channel, chatId, link, cancellationToken);
            _missing.Remove(threadId);
            _logger.LogInformation("El tema {ThreadId} queda vinculado a la sesión {PaneId}.", threadId, session.Agent.PaneId);
            return true;
        } finally {
            _gate.Release();
        }
    }

    private IChatTopicGateway? Gateway() {
        return _gateways.FirstOrDefault(g => g.Channel == ChatChannel.Telegram);
    }

    private async Task<SessionTopicLink> SyncPresentAsync(IChatTopicGateway gateway, string chatId, HerdrSession session, SessionTopicLink? link, string name, CancellationToken cancellationToken) {
        switch(link?.State) {
            case null:
                return await CreateAsync(gateway, chatId, session, name, cancellationToken);

            case SessionTopicState.Closed:
                try {
                    await gateway.ReopenTopicAsync(new ChatAddress(chatId, link.ThreadId), cancellationToken);
                    return await RenameIfNeededAsync(gateway, chatId, link with { State = SessionTopicState.Open }, name, cancellationToken);
                } catch(ChatTopicNotFoundException) {
                    return await CreateAsync(gateway, chatId, session, name, cancellationToken);
                }

            case SessionTopicState.Open:
                try {
                    return await RenameIfNeededAsync(gateway, chatId, link, name, cancellationToken);
                } catch(ChatTopicNotFoundException) {
                    _logger.LogInformation("El tema {ThreadId} de la sesión {PaneId} ya no existe: se recreará con su próxima actividad.", link.ThreadId, session.Agent.PaneId);
                    return link.AsDeletedByUser();
                }

            default:
                return link;
        }
    }

    private static async Task<SessionTopicLink> RenameIfNeededAsync(IChatTopicGateway gateway, string chatId, SessionTopicLink link, string name, CancellationToken cancellationToken) {
        if(string.Equals(link.Name, name, StringComparison.Ordinal)) {
            return link;
        }

        await gateway.RenameTopicAsync(new ChatAddress(chatId, link.ThreadId), name, cancellationToken);
        return link with { Name = name };
    }

    private static async Task<SessionTopicLink> CreateAsync(IChatTopicGateway gateway, string chatId, HerdrSession session, string name, CancellationToken cancellationToken) {
        var threadId = await gateway.CreateTopicAsync(chatId, name, cancellationToken);
        return new SessionTopicLink(session.Agent.PaneId, threadId, name, SessionTopicState.Open, TerminalId: session.Agent.TerminalId);
    }

    private static async Task RetireAsync(IChatTopicGateway gateway, ISessionTopicMap map, string chatId, SessionTopicLink link, ForumSessionClosedAction action, CancellationToken cancellationToken) {
        if(link.State is SessionTopicState.DeletedByUser or SessionTopicState.Silenced) {
            await map.RemoveAsync(_channel, chatId, link, cancellationToken);
            return;
        }

        var topic = new ChatAddress(chatId, link.ThreadId);
        try {
            if(action == ForumSessionClosedAction.Delete) {
                await gateway.DeleteTopicAsync(topic, cancellationToken);
            } else {
                await gateway.CloseTopicAsync(topic, cancellationToken);
            }
        } catch(ChatTopicNotFoundException) {
            await map.RemoveAsync(_channel, chatId, link, cancellationToken);
            return;
        }

        if(action == ForumSessionClosedAction.Delete) {
            await map.RemoveAsync(_channel, chatId, link, cancellationToken);
        } else {
            await map.SaveAsync(_channel, chatId, link with { State = SessionTopicState.Closed }, cancellationToken);
        }
    }
}
