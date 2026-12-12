namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrActivityTracker {

    private readonly Dictionary<string, Observation> _last = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _settlingSince = new(StringComparer.Ordinal);
    private HashSet<string> _delegatedLastTick = new(StringComparer.Ordinal);
    private bool _initialized;

    public IReadOnlyList<HerdrActivityEvent> Observe(
        IReadOnlyList<HerdrSession> sessions,
        IReadOnlySet<string> delegatedPanes,
        IReadOnlyCollection<string> ignoredNames,
        DateTimeOffset now) {
        var events = new List<HerdrActivityEvent>();
        foreach(var session in sessions) {
            var paneId = session.Agent.PaneId;
            var key = session.Key;
            var current = new Observation(session, session.Agent.Status.ToLowerInvariant(), session.Agent.StateSeq, now);
            var silent = !_initialized
                || delegatedPanes.Contains(paneId)
                || _delegatedLastTick.Contains(paneId)
                || IsIgnored(session, ignoredNames);

            if(silent) {
                _settlingSince.Remove(key);
            } else if(_last.TryGetValue(key, out var previous)) {
                var kind = Next(key, previous, current);
                if(kind != null) {
                    events.Add(new HerdrActivityEvent(kind.Value, session));
                }
            }

            _last[key] = current;
        }

        var open = sessions.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        foreach(var closed in _last.Keys.Where(key => !open.Contains(key)).ToList()) {
            if(_settlingSince.Remove(closed)) {
                events.Add(new HerdrActivityEvent(HerdrActivityKind.Finished, _last[closed].Session));
            }

            _last.Remove(closed);
        }

        _delegatedLastTick = new HashSet<string>(delegatedPanes, StringComparer.Ordinal);
        _initialized = true;
        return events;
    }

    private HerdrActivityKind? Next(string key, Observation previous, Observation current) {
        var kind = Classify(previous, current);
        if(HerdrAgentStatus.IsBusy(current.Status)) {
            _settlingSince.Remove(key);
            return kind;
        }

        if(kind == HerdrActivityKind.Finished && HerdrAgentStatus.IsBusy(previous.Status)) {
            _settlingSince[key] = current.At;
            return null;
        }

        if(!_settlingSince.TryGetValue(key, out var since)) {
            return kind;
        }

        if(current.At - since < HerdrAgentStatus.SettleTime) {
            return null;
        }

        _settlingSince.Remove(key);
        return HerdrActivityKind.Finished;
    }

    private static HerdrActivityKind? Classify(Observation previous, Observation current) {
        var seqChanged = current.Seq != 0 && current.Seq != previous.Seq;
        return current.Status switch {
            HerdrAgentStatus.Blocked when previous.Status != HerdrAgentStatus.Blocked || seqChanged => HerdrActivityKind.WaitingInput,
            HerdrAgentStatus.Done or HerdrAgentStatus.Idle when HerdrAgentStatus.IsBusy(previous.Status) => HerdrActivityKind.Finished,
            HerdrAgentStatus.Done when seqChanged && previous.Status is HerdrAgentStatus.Done or HerdrAgentStatus.Idle => HerdrActivityKind.Finished,
            _ => null
        };
    }

    private static bool IsIgnored(HerdrSession session, IReadOnlyCollection<string> ignoredNames) {
        return ignoredNames.Any(name =>
            string.Equals(name, session.Agent.Name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, session.TabLabel, StringComparison.OrdinalIgnoreCase));
    }

    private sealed record Observation(HerdrSession Session, string Status, long Seq, DateTimeOffset At);
}
