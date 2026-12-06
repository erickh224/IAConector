using System.Collections.Concurrent;

namespace IAConector.Application.Modules.HerdrSessions;

public sealed class HerdrCreatedSessionRegistry {

    private readonly ConcurrentDictionary<string, byte> _paneIds = new(StringComparer.OrdinalIgnoreCase);

    public void Add(string paneId) {
        _paneIds[paneId] = 0;
    }

    public bool Contains(string paneId) {
        return _paneIds.ContainsKey(paneId);
    }
}
