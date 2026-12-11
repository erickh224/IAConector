using System.Text;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrActivityMonitor : IHerdrActivityMonitor {

    private const int PermissionScreenLines = 40;
    private const int FallbackTailLines = 12;
    private const int MaxListedActions = 4;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHerdrClient _herdrClient;
    private readonly IHerdrDelegationCoordinator _delegations;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly IEnumerable<IChatButtonPrompt> _buttonPrompts;
    private readonly IHerdrTopicSynchronizer _topics;
    private readonly HerdrTopicIcons _topicIcons;
    private readonly IHerdrNotificationRouter _router;
    private readonly HerdrTurnMirror _mirror;
    private readonly HerdrTurnProgress _progress;
    private readonly TopicScreenSettings _screenSettings;
    private readonly HashSet<string> _presentFailing = new(StringComparer.Ordinal);
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrActivityMonitor> _logger;
    private readonly HerdrActivityTracker _tracker = new();
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _herdrDown;

    public HerdrActivityMonitor(
        IServiceScopeFactory scopeFactory,
        IHerdrClient herdrClient,
        IHerdrDelegationCoordinator delegations,
        IEnumerable<IChatOutboundClient> outboundClients,
        IEnumerable<IChatButtonPrompt> buttonPrompts,
        IHerdrTopicSynchronizer topics,
        HerdrTopicIcons topicIcons,
        IHerdrNotificationRouter router,
        HerdrTurnMirror mirror,
        HerdrTurnProgress progress,
        TopicScreenSettings screenSettings,
        IOptionsMonitor<HerdrSessionsOptions> options,
        TimeProvider timeProvider,
        ILogger<HerdrActivityMonitor> logger) {
        _scopeFactory = scopeFactory;
        _herdrClient = herdrClient;
        _delegations = delegations;
        _outboundClients = outboundClients;
        _buttonPrompts = buttonPrompts;
        _topics = topics;
        _topicIcons = topicIcons;
        _router = router;
        _mirror = mirror;
        _progress = progress;
        _screenSettings = screenSettings;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    private HerdrSessionsOptions Options => _options.CurrentValue;

    public async Task TickAsync(CancellationToken cancellationToken = default) {
        await _gate.WaitAsync(cancellationToken);
        try {
            if(!_router.CanNotify) {
                return;
            }

            IReadOnlyList<HerdrSession> sessions;
            try {
                sessions = await ListSessionsAsync(cancellationToken);
            } catch(InvalidOperationException ex) {
                _progress.StopTyping();
                if(_herdrDown) {
                    _logger.LogDebug("herdr sigue sin responder: {Error}", ex.Message);
                } else {
                    _herdrDown = true;
                    _logger.LogWarning("herdr no responde ({Error}): dejo de vigilar la actividad de las sesiones hasta que vuelva. No repito este aviso.", ex.Message);
                }

                return;
            }

            if(_herdrDown) {
                _herdrDown = false;
                _logger.LogInformation("herdr volvió a responder: retomo la vigilancia de la actividad de las sesiones.");
            }

            var topics = await _topics.SyncAsync(sessions, cancellationToken);
            await _topicIcons.ApplyAsync(topics, cancellationToken);

            var active = _delegations.ListActive();
            var delegatedKeys = KeysOf(active.Where(d => !d.Queued));
            var topicOf = OpenTopics(topics);
            var watched = sessions.Where(s => topicOf.ContainsKey(s.Key) && !IsIgnored(s)).Select(s => (s, topicOf[s.Key])).ToList();
            await PresentBlockedAsync(watched, cancellationToken);
            await _mirror.MirrorAsync(watched, delegatedKeys, cancellationToken);
            await _progress.UpdateAsync(watched, cancellationToken);

            var delegated = active.Where(d => !d.IsWatch).Select(d => d.PaneId).ToHashSet(StringComparer.Ordinal);
            var events = _tracker.Observe(sessions, delegated, Options.ActivityIgnoredSessionNames, _timeProvider.GetUtcNow());
            foreach(var activity in events) {
                if(activity.Kind == HerdrActivityKind.WaitingInput && AnswersWithButtons(activity.Session, topicOf)) {
                    continue;
                }

                if(activity.Kind == HerdrActivityKind.Finished && topicOf.ContainsKey(activity.Session.Key) && _mirror.Covers(activity.Session)) {
                    continue;
                }

                var buttons = new[] { new ChatButton("👀 Ver", $"{HerdrActivityButtons.Prefix}{HerdrActivityButtons.ViewAction}:{activity.Session.Agent.PaneId}") };
                var finished = new Dictionary<int, string>();
                string? waiting = null;
                foreach(var recipient in await _router.ResolveAsync(activity.Session, cancellationToken)) {
                    string? text;
                    if(activity.Kind == HerdrActivityKind.Finished) {
                        var lines = ReadLinesFor(recipient.ConversationId);
                        if(!finished.TryGetValue(lines, out text)) {
                            text = await DescribeFinishedAsync(activity.Session, lines, cancellationToken);
                            finished[lines] = text;
                        }
                    } else {
                        text = waiting ??= await DescribeWaitingAsync(activity.Session, cancellationToken);
                    }

                    await NotifyAsync(activity.Session, recipient, text, buttons, cancellationToken);
                }
            }
        } finally {
            _gate.Release();
        }
    }

    /// <summary>
    /// Toda sesión bloqueada con tema y que se pueda escribir recibe su diálogo con botones, aunque nadie la haya
    /// delegado; también la que ya esperaba antes de reiniciar el bot. Se revisa en cada ciclo por estado, no por evento:
    /// si el envío falla o el coordinador aún no carga, el ciclo siguiente lo reintenta. Si ya tiene una delegación
    /// enviada, el coordinador decide: esa delegación muestra su propio diálogo y solo una pregunta pedida desde otra
    /// conversación se copia al tema. Una que solo tiene instrucciones en cola recibe el suyo: la cola no avanza hasta
    /// que alguien responda.
    /// </summary>
    private async Task PresentBlockedAsync(IReadOnlyList<(HerdrSession Session, ChatRecipient Topic)> watched, CancellationToken cancellationToken) {
        foreach(var (session, topic) in watched) {
            if(HerdrAgentStatus.Normalize(session.Agent.Status) != HerdrAgentStatus.Blocked || !session.Writable) {
                continue;
            }

            try {
                await _delegations.PresentBlockedAsync(session, topic.Channel, topic.ConversationId, cancellationToken);
                _presentFailing.Remove(session.Key);
            } catch(Exception ex) when(ex is not OperationCanceledException) {
                if(_presentFailing.Add(session.Key)) {
                    _logger.LogWarning("No se pudo mostrar el permiso pendiente de la sesión {PaneId} ({Error}); lo reintento sin repetir este aviso.", session.Agent.PaneId, ex.Message);
                } else {
                    _logger.LogDebug("Sigo sin poder mostrar el permiso pendiente de la sesión {PaneId}: {Error}", session.Agent.PaneId, ex.Message);
                }
            }
        }
    }

    private static HashSet<string> KeysOf(IEnumerable<HerdrDelegationSnapshot> delegations) {
        return delegations.Select(d => d.TerminalId.Length > 0 ? d.TerminalId : d.PaneId).ToHashSet(StringComparer.Ordinal);
    }

    private static bool AnswersWithButtons(HerdrSession session, IReadOnlyDictionary<string, ChatRecipient> topicOf) {
        return session.Writable && topicOf.ContainsKey(session.Key);
    }

    private bool IsIgnored(HerdrSession session) {
        return Options.ActivityIgnoredSessionNames.Any(name =>
            string.Equals(name, session.Agent.Name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, session.TabLabel, StringComparison.OrdinalIgnoreCase));
    }

    private Dictionary<string, ChatRecipient> OpenTopics(IReadOnlyList<HerdrSessionTopic> topics) {
        var open = new Dictionary<string, ChatRecipient>(StringComparer.Ordinal);
        foreach(var (session, link) in topics) {
            if(_router.TopicOf(link) is { } topic) {
                open[session.Key] = topic;
            }
        }

        return open;
    }

    /// <summary>Lo fijado con /monitor en esa conversación; si no, DelegationReadLines, como el aviso final de una delegación.</summary>
    private int ReadLinesFor(string conversationId) {
        return _screenSettings.LinesFor(conversationId) ?? Math.Max(1, Options.DelegationReadLines);
    }

    public async Task<HerdrActivityButtonOutcome> HandleButtonAsync(string callbackData, ChatChannel channel, string fromUserId, string? conversationId = null, CancellationToken cancellationToken = default) {
        var parts = callbackData.StartsWith(HerdrActivityButtons.Prefix, StringComparison.Ordinal)
            ? callbackData[HerdrActivityButtons.Prefix.Length..].Split(':', 2)
            : [];
        if(parts.Length != 2 || parts[0] != HerdrActivityButtons.ViewAction) {
            return new HerdrActivityButtonOutcome("Botón inválido.", null);
        }

        // Lo decide quién apretó, no dónde: en el grupo de temas el botón lo ve todo el grupo.
        if(!_router.IsOwner(channel, fromUserId)) {
            return new HerdrActivityButtonOutcome("Solo el owner puede ver las sesiones.", null);
        }

        using var scope = _scopeFactory.CreateScope();
        var lines = conversationId == null ? null : _screenSettings.LinesFor(conversationId);
        var reading = await scope.ServiceProvider.GetRequiredService<IHerdrSessionManager>().ReadAsync(parts[1], lines, cancellationToken);
        if(reading == null) {
            return new HerdrActivityButtonOutcome("Esa sesión ya no está abierta.", "⚠️ Esa sesión ya no está abierta.");
        }

        var header = $"👀 {reading.Session.DisplayName} (#{reading.Session.Number}) · {StatusLabel(reading.Session.Agent.Status)} · últimas {reading.Lines} líneas";
        if(reading.Truncated) {
            header += " (recortado, se muestra el final)";
        }

        var body = string.IsNullOrWhiteSpace(reading.Text) ? "(pantalla vacía)" : reading.Text;
        return new HerdrActivityButtonOutcome("Listo.", $"{header}\n\n{body}");
    }

    private async Task<string> DescribeFinishedAsync(HerdrSession session, int lines, CancellationToken cancellationToken) {
        var text = new StringBuilder($"✅ {session.DisplayName} (#{session.Number}) terminó\n");
        try {
            var raw = await _herdrClient.ReadAsync(session.Agent.PaneId, lines, HerdrReadSource.History, cancellationToken);
            var turn = AgentTurnReader.ReadLastTurn(AgentScreenTrimmer.StripChrome(raw), Math.Max(100, Options.ActivityReplyChars));
            if(turn.Actions.Count > 0) {
                var extra = turn.Actions.Count > MaxListedActions ? $" y {turn.Actions.Count - MaxListedActions} más" : string.Empty;
                text.Append($"🔧 {string.Join(", ", turn.Actions.Take(MaxListedActions).Select(a => Shorten(a, 50)))}{extra}\n");
            }

            text.Append('\n').Append(turn.Reply ?? "(no encontré la respuesta en pantalla; tócale Ver)");
        } catch(InvalidOperationException ex) {
            text.Append($"\n(no pude leer la pantalla: {ex.Message})");
        }

        return text.ToString();
    }

    private async Task<string> DescribeWaitingAsync(HerdrSession session, CancellationToken cancellationToken) {
        var text = new StringBuilder($"⏸️ {session.DisplayName} (#{session.Number}) espera tu respuesta\n\n");
        try {
            var screen = await _herdrClient.ReadAsync(session.Agent.PaneId, PermissionScreenLines, HerdrReadSource.Visible, cancellationToken);
            var prompt = AgentTurnReader.ReadPermissionPrompt(screen);
            if(prompt != null) {
                text.Append(prompt.Question.Length > 0 ? prompt.Question : "(sin texto de pregunta)");
                foreach(var option in prompt.Options) {
                    text.Append($"\n{option.Key}. {option.Label}");
                }
            } else {
                text.Append(AgentScreenTrimmer.Tail(AgentScreenTrimmer.StripChrome(screen), FallbackTailLines));
            }
        } catch(InvalidOperationException ex) {
            text.Append($"(no pude leer la pantalla: {ex.Message})");
        }

        return text.ToString();
    }

    /// <summary>Si el tema de la sesión ya no existe, el aviso va al tema recreado; nunca cae al privado.</summary>
    private async Task NotifyAsync(HerdrSession session, ChatRecipient recipient, string text, IReadOnlyList<ChatButton> buttons, CancellationToken cancellationToken) {
        try {
            await SendAsync(recipient.Channel, recipient.ConversationId, text, buttons, cancellationToken);
        } catch(ChatTopicNotFoundException) {
            try {
                var replacement = await _router.ReplaceMissingTopicAsync(session, cancellationToken);
                if(replacement != null) {
                    await SendAsync(replacement.Channel, replacement.ConversationId, text, buttons, cancellationToken);
                }
            } catch(Exception ex) when(ex is not OperationCanceledException) {
                _logger.LogWarning(ex, "No se pudo recrear el tema borrado de la sesión {PaneId}.", session.Agent.PaneId);
            }
        }
    }

    private async Task SendAsync(ChatChannel channel, string conversationId, string text, IReadOnlyList<ChatButton> buttons, CancellationToken cancellationToken) {
        try {
            var prompt = _buttonPrompts.FirstOrDefault(p => p.Channel == channel);
            if(prompt != null) {
                await prompt.SendWithButtonsAsync(conversationId, text, buttons, cancellationToken);
                return;
            }

            var client = _outboundClients.FirstOrDefault(c => c.Channel == channel);
            if(client != null) {
                await client.SendTextAsync(new OutboundChatMessage { Channel = channel, ConversationId = conversationId, Text = text }, cancellationToken);
            }
        } catch(Exception ex) when(ex is not OperationCanceledException and not ChatTopicNotFoundException) {
            _logger.LogError(ex, "No se pudo avisar la actividad de herdr a {Channel}.", channel);
        }
    }

    private async Task<IReadOnlyList<HerdrSession>> ListSessionsAsync(CancellationToken cancellationToken) {
        using var scope = _scopeFactory.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IHerdrSessionManager>().ListAsync(cancellationToken);
    }

    private static string StatusLabel(string status) {
        return status.ToLowerInvariant() switch {
            "working" => "trabajando",
            "blocked" => "esperando respuesta",
            "done" => "terminó",
            "idle" => "inactiva",
            _ => status
        };
    }

    private static string Shorten(string text, int maxChars) {
        return text.Length <= maxChars ? text : text[..(maxChars - 1)].TrimEnd() + "…";
    }
}
