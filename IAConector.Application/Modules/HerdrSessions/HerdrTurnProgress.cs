using System.Text;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Abstractions.Chat;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrTurnProgress {

    public static readonly TimeSpan EditInterval = TimeSpan.FromSeconds(60);

    private readonly IEnumerable<IChatProgressReporter> _reporters;
    private readonly IEnumerable<IChatTypingKeeper> _typingKeepers;
    private readonly ClaudeTranscriptLocator _transcripts;
    private readonly TopicScreenSettings _topicSettings;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrTurnProgress> _logger;
    private readonly Dictionary<string, Turn> _turns = new(StringComparer.Ordinal);

    public HerdrTurnProgress(
        IEnumerable<IChatProgressReporter> reporters,
        IEnumerable<IChatTypingKeeper> typingKeepers,
        ClaudeTranscriptLocator transcripts,
        TopicScreenSettings topicSettings,
        IOptionsMonitor<HerdrSessionsOptions> options,
        TimeProvider timeProvider,
        ILogger<HerdrTurnProgress> logger) {
        _reporters = reporters;
        _typingKeepers = typingKeepers;
        _transcripts = transcripts;
        _topicSettings = topicSettings;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task UpdateAsync(IReadOnlyList<(HerdrSession Session, ChatRecipient Topic)> topics, CancellationToken cancellationToken) {
        var now = _timeProvider.GetUtcNow();
        var present = new HashSet<string>(StringComparer.Ordinal);
        foreach(var (session, topic) in topics) {
            present.Add(session.Key);
            await ObserveAsync(session, topic, now, cancellationToken);
        }

        foreach(var gone in _turns.Keys.Where(key => !present.Contains(key)).ToList()) {
            await EndAsync(gone, now, cancellationToken);
        }
    }

    public void StopTyping() {
        foreach(var turn in _turns.Values) {
            turn.StopTyping();
        }
    }

    private async Task ObserveAsync(HerdrSession session, ChatRecipient topic, DateTimeOffset now, CancellationToken cancellationToken) {
        var key = session.Key;
        var status = HerdrAgentStatus.Normalize(session.Agent.Status);
        if(_turns.TryGetValue(key, out var turn) && turn.Topic != topic) {
            await EndAsync(key, now, cancellationToken);
            turn = null;
        }

        if(!HerdrAgentStatus.IsBusy(status)) {
            if(turn == null) {
                return;
            }

            turn.StopTyping();
            turn.QuietSince ??= now;
            if(now - turn.QuietSince.Value >= HerdrAgentStatus.SettleTime) {
                await EndAsync(key, now, cancellationToken);
            }

            return;
        }

        if(turn == null) {
            var file = _transcripts.Find(session.Agent.AgentSessionId);
            turn = new Turn(topic, now, file, file == null ? 0 : ClaudeTranscript.LastTurnStart(file));
            _turns[key] = turn;
        }

        turn.QuietSince = null;
        if(status == HerdrAgentStatus.Working) {
            turn.Typing ??= _typingKeepers.FirstOrDefault(k => k.Channel == topic.Channel)?.Start(topic.ConversationId);
            turn.ShowsWaiting = false;
        } else {
            turn.StopTyping();
        }

        await ReportAsync(session, turn, status, now, cancellationToken);
    }

    private async Task ReportAsync(HerdrSession session, Turn turn, string status, DateTimeOffset now, CancellationToken cancellationToken) {
        var after = _options.CurrentValue.ProgressAfterSeconds;
        var blocked = status == HerdrAgentStatus.Blocked;
        if(after <= 0 || !_topicSettings.ProgressOn(turn.Topic.ConversationId) || now - turn.StartedAt < TimeSpan.FromSeconds(after)
            || (blocked ? turn.ShowsWaiting : now < turn.NextReportAt)) {
            return;
        }

        var reporter = _reporters.FirstOrDefault(r => r.Channel == turn.Topic.Channel);
        if(reporter == null) {
            return;
        }

        var text = Describe(turn, status, now);
        try {
            var shown = false;
            if(turn.Handle == null) {
                turn.Handle = await reporter.StartUnlessThrottledAsync(turn.Topic.ConversationId, text, cancellationToken);
                shown = turn.Handle != null;
            } else {
                shown = await reporter.UpdateUnlessThrottledAsync(turn.Topic.ConversationId, turn.Handle, text, cancellationToken);
            }

            if(shown) {
                turn.NextReportAt = now + EditInterval;
                turn.ShowsWaiting = blocked;
            }
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            turn.NextReportAt = now + EditInterval;
            _logger.LogDebug("No pude dejar el avance de la sesión {PaneId} en su tema: {Error}", session.Agent.PaneId, ex.Message);
        }
    }

    private async Task EndAsync(string key, DateTimeOffset now, CancellationToken cancellationToken) {
        if(!_turns.Remove(key, out var turn)) {
            return;
        }

        turn.StopTyping();
        var reporter = _reporters.FirstOrDefault(r => r.Channel == turn.Topic.Channel);
        if(turn.Handle == null || reporter == null) {
            return;
        }

        try {
            await reporter.UpdateAsync(turn.Topic.ConversationId, turn.Handle, Summary(turn, turn.QuietSince ?? now), cancellationToken);
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogDebug("No pude cerrar el avance del tema {Topic}: {Error}", turn.Topic.ConversationId, ex.Message);
        }
    }

    private static string Describe(Turn turn, string status, DateTimeOffset now) {
        var label = status == HerdrAgentStatus.Blocked ? "⏸️ Esperando tu respuesta" : "⏳ Trabajando";
        var text = new StringBuilder($"{label} · {ClaudeTranscript.Elapsed(now - turn.StartedAt)}");
        var (steps, last) = ReadSteps(turn);
        if(steps > 0) {
            text.Append($" · {steps} {(steps == 1 ? "paso" : "pasos")}");
        }

        if(last.Length > 0) {
            text.Append($" · último: {last}");
        }

        return text.ToString();
    }

    private static string Summary(Turn turn, DateTimeOffset endedAt) {
        var text = new StringBuilder($"✅ Terminó tras {ClaudeTranscript.Elapsed(endedAt - turn.StartedAt)}");
        var (steps, _) = ReadSteps(turn);
        if(steps > 0) {
            text.Append($" · {steps} {(steps == 1 ? "paso" : "pasos")}");
        }

        return text.ToString();
    }

    private static (int Steps, string Last) ReadSteps(Turn turn) {
        if(turn.File == null) {
            return (0, string.Empty);
        }

        var turns = ClaudeTranscript.ReadTurnsAfter(turn.File, turn.From).Turns;
        return (turns.Sum(t => t.Steps), turns.LastOrDefault(t => t.LastStep.Length > 0)?.LastStep ?? string.Empty);
    }

    private sealed class Turn(ChatRecipient topic, DateTimeOffset startedAt, string? file, long from) {
        public ChatRecipient Topic { get; } = topic;
        public DateTimeOffset StartedAt { get; } = startedAt;
        public string? File { get; } = file;
        public long From { get; } = from;
        public DateTimeOffset? QuietSince { get; set; }
        public DateTimeOffset NextReportAt { get; set; } = DateTimeOffset.MinValue;
        public string? Handle { get; set; }
        public bool ShowsWaiting { get; set; }
        public IDisposable? Typing { get; set; }

        public void StopTyping() {
            Typing?.Dispose();
            Typing = null;
        }
    }
}
