using System.Text;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Reenvía al tema de cada sesión los turnos que nadie pidió desde el chat (escritos en la terminal o que empezó el
/// agente), leídos de su transcript: la respuesta entera, con el pie de tiempo, pasos y archivos, y el prompt citado.
/// <list type="bullet">
/// <item>Solo cuando la sesión lleva <see cref="HerdrAgentStatus.SettleTime"/> quieta y sin delegaciones: los turnos de una
/// delegación los avisa ella (<see cref="HerdrTranscriptMarks"/>). Un turno con la herramienta abierta espera.</item>
/// <item>La marca avanza turno a turno y solo si el envío salió; un envío que falla se reintenta cada vez más espaciado
/// y se descarta tras <see cref="MaxSendAttempts"/> intentos.</item>
/// <item>Una sesión que se ve por primera vez trabajando reenvía su turno en curso cuando termine; el historial anterior, no.</item>
/// <item>Si se juntaron muchos (tras un corte largo), van los últimos <see cref="MaxTurnsPerPass"/> con una nota.</item>
/// <item>Las imágenes y PDF que menciona un turno reenviado van después, por <see cref="HerdrReplyFilesQueue"/>.</item>
/// </list>
/// </summary>
internal sealed class HerdrTurnMirror {

    public const int MaxReplyChars = 44_000;

    private const int MaxTurnsPerPass = 3;
    private const int MaxEmptyAnswerReads = 3;
    private const int MaxSendAttempts = 8;
    private const int PromptPreviewChars = 200;

    private static readonly TimeSpan StoreBudget = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RetryBase = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan StaleClaimMargin = TimeSpan.FromMinutes(30);

    private readonly ClaudeTranscriptLocator _transcripts;
    private readonly HerdrTranscriptMarks _marks;
    private readonly HerdrReplyFilesQueue _replyFiles;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly IHerdrNotificationRouter _router;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrTurnMirror> _logger;
    private readonly Dictionary<string, DateTimeOffset> _quietSince = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _emptyReads = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int Attempts, DateTimeOffset NextAt)> _failures = new(StringComparer.Ordinal);

    public HerdrTurnMirror(
        ClaudeTranscriptLocator transcripts,
        HerdrTranscriptMarks marks,
        HerdrReplyFilesQueue replyFiles,
        IEnumerable<IChatOutboundClient> outboundClients,
        IHerdrNotificationRouter router,
        IOptionsMonitor<HerdrSessionsOptions> options,
        TimeProvider timeProvider,
        ILogger<HerdrTurnMirror> logger) {
        _transcripts = transcripts;
        _marks = marks;
        _replyFiles = replyFiles;
        _outboundClients = outboundClients;
        _router = router;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public bool Enabled => _options.CurrentValue.MirrorTerminalTurns;

    /// <summary>True si los turnos de la sesión los reenvía el espejo: entonces el aviso raspado de la pantalla sobra.</summary>
    public bool Covers(HerdrSession session) {
        return Enabled && _transcripts.Find(session.Agent.AgentSessionId) != null;
    }

    /// <param name="topics">Las sesiones con tema abierto.</param>
    /// <param name="delegated">Terminales con una delegación en curso: esas no se tocan.</param>
    public async Task MirrorAsync(IReadOnlyList<(HerdrSession Session, ChatRecipient Topic)> topics, IReadOnlySet<string> delegated, CancellationToken cancellationToken) {
        var now = _timeProvider.GetUtcNow();
        TrackQuiet(topics.Select(t => t.Session).ToList(), now);
        if(!Enabled || topics.Count == 0) {
            return;
        }

        await _marks.EnsureLoadedAsync(StoreBudget, cancellationToken);
        foreach(var (session, topic) in topics) {
            if(delegated.Contains(session.Key)) {
                continue;
            }

            try {
                await MirrorSessionAsync(session, topic, now, cancellationToken);
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                _logger.LogWarning("No pude leer el transcript de la sesión {PaneId}: {Error}", session.Agent.PaneId, ex.Message);
            }
        }

        await _marks.FlushAsync(StoreBudget, cancellationToken);
        _replyFiles.StartSending(cancellationToken);
    }

    private async Task MirrorSessionAsync(HerdrSession session, ChatRecipient topic, DateTimeOffset now, CancellationToken cancellationToken) {
        if(_transcripts.Find(session.Agent.AgentSessionId) is not { } file) {
            return;
        }

        var key = session.Key;
        var busy = HerdrAgentStatus.IsBusy(HerdrAgentStatus.Normalize(session.Agent.Status));
        var staleClaim = TimeSpan.FromMinutes(Math.Max(1, _options.CurrentValue.DelegationTimeoutMinutes)) + StaleClaimMargin;
        var window = _marks.Window(key, file, () => busy ? ClaudeTranscript.LastTurnStart(file) : ClaudeTranscript.Size(file), staleClaim);
        if(window == null || (_failures.TryGetValue(key, out var failure) && now < failure.NextAt)) {
            return;
        }

        long? limit = null;
        if(window.ClaimFrom is { } claimFrom) {
            if(window.Mark >= claimFrom) {
                return;
            }

            limit = claimFrom;
        } else if(!IsSettled(key, now)) {
            return;
        }

        var read = ClaudeTranscript.ReadTurnsAfter(file, window.Mark, limit);
        var turns = read.Turns.ToList();
        var end = read.End;
        if(limit == null && turns.Count > 0 && turns[^1].Open) {
            end = turns[^1].Start;
            turns.RemoveAt(turns.Count - 1);
        }

        if(limit == null && turns.Any(t => t.Answer.Length == 0) && _emptyReads.GetValueOrDefault(key) < MaxEmptyAnswerReads) {
            _emptyReads[key] = _emptyReads.GetValueOrDefault(key) + 1;
            return;
        }

        _emptyReads.Remove(key);
        var answered = turns.Where(t => t.Answer.Length > 0).ToList();
        var skipped = Math.Max(0, answered.Count - MaxTurnsPerPass);
        answered = answered.Skip(skipped).ToList();
        for(var i = 0; i < answered.Count; i++) {
            var text = Format(answered[i], i == 0 ? skipped : 0);
            var (sent, sentTo) = await SendAsync(session, topic, new MirroredTurn(text, file, answered[i]), cancellationToken);
            if(!sent && !GiveUp(key, session, now)) {
                _marks.Advance(key, file, answered[i].Start);
                return;
            }

            if(sentTo != null) {
                _replyFiles.Enqueue(new QueuedReplyFiles($"el turno de la sesión {session.Agent.PaneId}", sentTo.Channel, sentTo.ConversationId, new HerdrReplyFiles(answered[i].Answer, session.Writable ? session.Agent.Cwd : null)));
            }

            _failures.Remove(key);
            _marks.Advance(key, file, i + 1 < answered.Count ? answered[i + 1].Start : end);
        }

        _marks.Advance(key, file, end);
    }

    /// <summary>Anota el fallo y espera más antes del próximo intento; tras <see cref="MaxSendAttempts"/>, descarta el turno (true) para no trabar los siguientes.</summary>
    private bool GiveUp(string key, HerdrSession session, DateTimeOffset now) {
        var attempts = _failures.TryGetValue(key, out var failure) ? failure.Attempts + 1 : 1;
        if(attempts >= MaxSendAttempts) {
            _logger.LogError("No pude reenviar un turno de la sesión {PaneId} tras {Attempts} intentos; lo descarto.", session.Agent.PaneId, attempts);
            return true;
        }

        var delay = TimeSpan.FromTicks((long)Math.Min(RetryBase.Ticks * Math.Pow(2, attempts - 1), MaxRetryDelay.Ticks));
        _failures[key] = (attempts, now + delay);
        return false;
    }

    /// <summary>Si el turno quedó resuelto y adónde salió: su tema o, si lo borraron, el que lo reemplaza (null si no hay).</summary>
    private async Task<(bool Sent, ChatRecipient? To)> SendAsync(HerdrSession session, ChatRecipient topic, MirroredTurn turn, CancellationToken cancellationToken) {
        try {
            await SendToAsync(topic, turn, cancellationToken);
            return (true, topic);
        } catch(ChatTopicNotFoundException) {
            try {
                if(await _router.ReplaceMissingTopicAsync(session, cancellationToken) is { } replacement) {
                    await SendToAsync(replacement, turn, cancellationToken);
                    return (true, replacement);
                }

                return (true, null);
            } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
                _logger.LogWarning("No pude reenviar el turno de la sesión {PaneId} a su tema recreado: {Error}", session.Agent.PaneId, ex.Message);
            }
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning("No pude reenviar el turno de la sesión {PaneId}: {Error}", session.Agent.PaneId, ex.Message);
        }

        return (false, null);
    }

    private async Task SendToAsync(ChatRecipient topic, MirroredTurn turn, CancellationToken cancellationToken) {
        var client = _outboundClients.FirstOrDefault(c => c.Channel == topic.Channel);
        if(client != null) {
            var buttons = HerdrTurnButtons.For(topic.Channel, turn.File, turn.Turn);
            await client.SendTextAsync(new OutboundChatMessage { Channel = topic.Channel, ConversationId = topic.ConversationId, Text = turn.Text, Buttons = buttons }, cancellationToken);
        }
    }

    /// <summary>"&gt; 💬 prompt" (si se escribió en la terminal), la respuesta y el pie.</summary>
    internal static string Format(ClaudeTranscriptTurn turn, int skipped = 0) {
        var text = new StringBuilder();
        if(skipped > 0) {
            text.Append(skipped == 1 ? "(omití 1 turno anterior)\n\n" : $"(omití {skipped} turnos anteriores)\n\n");
        }

        if(turn.Prompt is { Length: > 0 } prompt) {
            text.Append("> 💬 ").Append(Shorten(prompt.ReplaceLineEndings(" "), PromptPreviewChars)).Append("\n\n");
        }

        text.Append(turn.Answer.Length > MaxReplyChars ? $"{turn.Answer[..MaxReplyChars].TrimEnd()}\n\n(respuesta truncada: usa /leer)" : turn.Answer);
        var footer = ClaudeTranscript.Footer(turn);
        if(footer.Length > 0) {
            text.Append("\n\n").Append(footer);
        }

        return text.ToString();
    }

    private void TrackQuiet(IReadOnlyList<HerdrSession> sessions, DateTimeOffset now) {
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach(var session in sessions) {
            present.Add(session.Key);
            if(HerdrAgentStatus.IsBusy(HerdrAgentStatus.Normalize(session.Agent.Status))) {
                _quietSince.Remove(session.Key);
            } else {
                _quietSince.TryAdd(session.Key, now);
            }
        }

        foreach(var gone in _quietSince.Keys.Concat(_emptyReads.Keys).Concat(_failures.Keys).Where(k => !present.Contains(k)).Distinct().ToList()) {
            _quietSince.Remove(gone);
            _emptyReads.Remove(gone);
            _failures.Remove(gone);
        }
    }

    private bool IsSettled(string key, DateTimeOffset now) {
        return _quietSince.TryGetValue(key, out var since) && now - since >= HerdrAgentStatus.SettleTime;
    }

    private static string Shorten(string text, int maxChars) {
        return text.Length <= maxChars ? text : text[..(maxChars - 1)].TrimEnd() + "…";
    }

    private sealed record MirroredTurn(string Text, string File, ClaudeTranscriptTurn Turn);
}
