using System.Text;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrTurnMirror {

    public const int MaxReplyChars = 44_000;

    private const int _maxTurnsPerPass = 3;
    private const int _maxEmptyAnswerReads = 3;
    private const int _maxSendAttempts = 8;
    private const int _promptPreviewChars = 200;

    private static readonly TimeSpan _storeBudget = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _retryBase = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _maxRetryDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _staleClaimMargin = TimeSpan.FromMinutes(30);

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

    public bool Covers(HerdrSession session) {
        return Enabled && _transcripts.Find(session.Agent.AgentSessionId) != null;
    }

    public async Task MirrorAsync(IReadOnlyList<(HerdrSession Session, ChatRecipient Topic)> topics, IReadOnlySet<string> delegated, CancellationToken cancellationToken) {
        var now = _timeProvider.GetUtcNow();
        TrackQuiet(topics.Select(t => t.Session).ToList(), now);
        if(!Enabled || topics.Count == 0) {
            return;
        }

        await _marks.EnsureLoadedAsync(_storeBudget, cancellationToken);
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

        await _marks.FlushAsync(_storeBudget, cancellationToken);
        _replyFiles.StartSending(cancellationToken);
    }

    private async Task MirrorSessionAsync(HerdrSession session, ChatRecipient topic, DateTimeOffset now, CancellationToken cancellationToken) {
        if(_transcripts.Find(session.Agent.AgentSessionId) is not { } file) {
            return;
        }

        var key = session.Key;
        var busy = HerdrAgentStatus.IsBusy(HerdrAgentStatus.Normalize(session.Agent.Status));
        var staleClaim = TimeSpan.FromMinutes(Math.Max(1, _options.CurrentValue.DelegationTimeoutMinutes)) + _staleClaimMargin;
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

        if(limit == null && turns.Any(t => t.Answer.Length == 0) && _emptyReads.GetValueOrDefault(key) < _maxEmptyAnswerReads) {
            _emptyReads[key] = _emptyReads.GetValueOrDefault(key) + 1;
            return;
        }

        _emptyReads.Remove(key);
        var answered = turns.Where(t => t.Answer.Length > 0).ToList();
        var skipped = Math.Max(0, answered.Count - _maxTurnsPerPass);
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

    private bool GiveUp(string key, HerdrSession session, DateTimeOffset now) {
        var attempts = _failures.TryGetValue(key, out var failure) ? failure.Attempts + 1 : 1;
        if(attempts >= _maxSendAttempts) {
            _logger.LogError("No pude reenviar un turno de la sesión {PaneId} tras {Attempts} intentos; lo descarto.", session.Agent.PaneId, attempts);
            return true;
        }

        var delay = TimeSpan.FromTicks((long)Math.Min(_retryBase.Ticks * Math.Pow(2, attempts - 1), _maxRetryDelay.Ticks));
        _failures[key] = (attempts, now + delay);
        return false;
    }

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

    internal static string Format(ClaudeTranscriptTurn turn, int skipped = 0) {
        var text = new StringBuilder();
        if(skipped > 0) {
            text.Append(skipped == 1 ? "(omití 1 turno anterior)\n\n" : $"(omití {skipped} turnos anteriores)\n\n");
        }

        if(turn.Prompt is { Length: > 0 } prompt) {
            text.Append("> 💬 ").Append(Shorten(prompt.ReplaceLineEndings(" "), _promptPreviewChars)).Append("\n\n");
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
