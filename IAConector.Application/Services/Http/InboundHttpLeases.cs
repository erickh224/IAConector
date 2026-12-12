using System.Collections.Concurrent;

namespace IAConector.Application.Services.Http;

/// <summary>Quién necesita el puerto HTTP y hasta cuándo.</summary>
public sealed class InboundHttpLeases {

    private readonly ConcurrentDictionary<string, DateTimeOffset> _until = new(StringComparer.Ordinal);

    public void Hold(string key, DateTimeOffset until) {
        _until.AddOrUpdate(key, until, (_, current) => current > until ? current : until);
    }

    public void Release(string key) {
        _until.TryRemove(key, out _);
    }

    /// <summary>True si queda alguno vigente; de paso olvida los vencidos.</summary>
    public bool AnyActive(DateTimeOffset now) {
        foreach(var expired in _until.Where(x => x.Value <= now)) {
            _until.TryRemove(expired);
        }

        return !_until.IsEmpty;
    }
}
