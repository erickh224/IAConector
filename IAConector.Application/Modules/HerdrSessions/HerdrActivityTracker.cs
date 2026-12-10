namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrActivityTracker {

    private const string Working = "working";
    private const string Blocked = "blocked";
    private const string Done = "done";
    private const string Idle = "idle";

    private readonly Dictionary<string, (string Status, long Seq)> _last = new(StringComparer.Ordinal);
    private HashSet<string> _delegatedLastTick = new(StringComparer.Ordinal);
    private bool _initialized;

    public IReadOnlyList<HerdrActivityEvent> Observe(
        IReadOnlyList<HerdrSession> sessions,
        IReadOnlySet<string> delegatedPanes,
        IReadOnlyCollection<string> ignoredNames) {
        var events = new List<HerdrActivityEvent>();
        foreach(var session in sessions) {
            var paneId = session.Agent.PaneId;
            var key = session.Key;
            var current = (Status: session.Agent.Status.ToLowerInvariant(), Seq: session.Agent.StateSeq);
            var silent = !_initialized
                || delegatedPanes.Contains(paneId)
                || _delegatedLastTick.Contains(paneId)
                || IsIgnored(session, ignoredNames);

            if(!silent && _last.TryGetValue(key, out var previous)) {
                var kind = Classify(previous, current);
                if(kind != null) {
                    events.Add(new HerdrActivityEvent(kind.Value, session));
                }
            }

            _last[key] = current;
        }

        var open = sessions.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        foreach(var closed in _last.Keys.Where(key => !open.Contains(key)).ToList()) {
            _last.Remove(closed);
        }

        _delegatedLastTick = new HashSet<string>(delegatedPanes, StringComparer.Ordinal);
        _initialized = true;
        return events;
    }

    private static HerdrActivityKind? Classify((string Status, long Seq) previous, (string Status, long Seq) current) {
        var seqChanged = current.Seq != 0 && current.Seq != previous.Seq;
        return current.Status switch {
            Blocked when previous.Status != Blocked || seqChanged => HerdrActivityKind.WaitingInput,
            Done or Idle when previous.Status is Working or Blocked => HerdrActivityKind.Finished,
            Done when seqChanged && previous.Status is Done or Idle => HerdrActivityKind.Finished,
            _ => null
        };
    }

    private static bool IsIgnored(HerdrSession session, IReadOnlyCollection<string> ignoredNames) {
        return ignoredNames.Any(name =>
            string.Equals(name, session.Agent.Name, StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, session.TabLabel, StringComparison.OrdinalIgnoreCase));
    }
}
