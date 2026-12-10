using IAConector.Application.Modules.HerdrSessions;
using Maxxa.Shared.Abstractions.Chat;
using Maxxa.Shared.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.SessionTopics;

/// <summary>
/// Corre dentro del vigilante de actividad (cada 30 s): crea el tema de cada sesión nueva, lo renombra si
/// cambia la pestaña, lo cierra cuando la sesión se cierra y lo reabre si el pane vuelve. Nunca borra.
/// Un fallo en un tema se registra y no frena a los demás.
/// </summary>
internal sealed class HerdrTopicSynchronizer : IHerdrTopicSynchronizer {

    private static readonly string Channel = ChatChannel.Telegram.ToString();

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IEnumerable<IChatTopicGateway> _gateways;
    private readonly IOptionsMonitor<TelegramForumOptions> _options;
    private readonly ILogger<HerdrTopicSynchronizer> _logger;

    public HerdrTopicSynchronizer(
        IServiceScopeFactory scopeFactory,
        IEnumerable<IChatTopicGateway> gateways,
        IOptionsMonitor<TelegramForumOptions> options,
        ILogger<HerdrTopicSynchronizer> logger) {
        _scopeFactory = scopeFactory;
        _gateways = gateways;
        _options = options;
        _logger = logger;
    }

    public async Task SyncAsync(IReadOnlyList<HerdrSession> sessions, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        var gateway = _gateways.FirstOrDefault(g => g.Channel == ChatChannel.Telegram);
        if(!options.IsForumEnabled || gateway == null) {
            return;
        }

        var chatId = options.ForumChatId.Trim();
        using var scope = _scopeFactory.CreateScope();
        var map = scope.ServiceProvider.GetRequiredService<ISessionTopicMap>();
        var links = (await map.ListAsync(Channel, chatId, cancellationToken)).ToDictionary(l => l.PaneId, StringComparer.Ordinal);

        foreach(var session in sessions) {
            var name = HerdrTopicNamer.Name(session, options.WorkspaceNames);
            try {
                var link = links.GetValueOrDefault(session.Agent.PaneId);
                var updated = link == null
                    ? await CreateAsync(gateway, chatId, session.Agent.PaneId, name, cancellationToken)
                    : await EnsureOpenAndNamedAsync(gateway, chatId, link, name, cancellationToken);
                if(updated != link) {
                    await map.SaveAsync(Channel, chatId, updated, cancellationToken);
                }
            } catch(Exception ex) when(ex is not OperationCanceledException) {
                _logger.LogWarning(ex, "No se pudo sincronizar el tema de la sesión {PaneId} ({Name}).", session.Agent.PaneId, name);
            }
        }

        // Una lista vacía suele ser herdr reiniciándose, no que se cerró todo: no se cierran temas en masa.
        if(!options.CloseTopicsOfClosedSessions || sessions.Count == 0) {
            return;
        }

        var open = sessions.Select(s => s.Agent.PaneId).ToHashSet(StringComparer.Ordinal);
        foreach(var link in links.Values.Where(l => l.IsOpen && !open.Contains(l.PaneId))) {
            try {
                await gateway.CloseTopicAsync(new ChatAddress(chatId, link.ThreadId), cancellationToken);
            } catch(ChatTopicNotFoundException) {
                // Ya lo borraron a mano: alcanza con marcarlo cerrado.
            } catch(Exception ex) when(ex is not OperationCanceledException) {
                _logger.LogWarning(ex, "No se pudo cerrar el tema {ThreadId} de la sesión {PaneId}.", link.ThreadId, link.PaneId);
                continue;
            }

            await map.SaveAsync(Channel, chatId, link with { IsOpen = false }, cancellationToken);
        }
    }

    private static async Task<SessionTopicLink> CreateAsync(IChatTopicGateway gateway, string chatId, string paneId, string name, CancellationToken cancellationToken) {
        var threadId = await gateway.CreateTopicAsync(chatId, name, cancellationToken);
        return new SessionTopicLink(paneId, threadId, name, IsOpen: true);
    }

    private static async Task<SessionTopicLink> EnsureOpenAndNamedAsync(IChatTopicGateway gateway, string chatId, SessionTopicLink link, string name, CancellationToken cancellationToken) {
        var topic = new ChatAddress(chatId, link.ThreadId);
        try {
            if(!link.IsOpen) {
                await gateway.ReopenTopicAsync(topic, cancellationToken);
                link = link with { IsOpen = true };
            }

            if(!string.Equals(link.Name, name, StringComparison.Ordinal)) {
                await gateway.RenameTopicAsync(topic, name, cancellationToken);
                link = link with { Name = name };
            }

            return link;
        } catch(ChatTopicNotFoundException) {
            return await CreateAsync(gateway, chatId, link.PaneId, name, cancellationToken);
        }
    }
}
