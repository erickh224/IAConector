using IAConector.Abstractions.Persistence;

namespace IAConector.Tests.Modules.HerdrSessions;

internal sealed class InMemoryHerdrTranscriptMarkStore : IHerdrTranscriptMarkStore {
    private readonly Dictionary<string, StoredTranscriptMark> _rows = new(StringComparer.Ordinal);

    public bool FailLoads { get; set; }

    public bool FailSaves { get; set; }

    public IReadOnlyDictionary<string, StoredTranscriptMark> Rows {
        get {
            lock(_rows) {
                return new Dictionary<string, StoredTranscriptMark>(_rows);
            }
        }
    }

    public Task<IReadOnlyList<StoredTranscriptMark>> LoadAsync(CancellationToken cancellationToken = default) {
        if(FailLoads) {
            throw new InvalidOperationException("la base no responde");
        }

        lock(_rows) {
            return Task.FromResult<IReadOnlyList<StoredTranscriptMark>>(_rows.Values.ToList());
        }
    }

    public Task SaveAsync(StoredTranscriptMark mark, CancellationToken cancellationToken = default) {
        if(FailSaves) {
            throw new InvalidOperationException("la base no responde");
        }

        lock(_rows) {
            _rows[mark.TerminalId] = mark;
        }

        return Task.CompletedTask;
    }

    public Task PurgeAsync(DateTimeOffset updatedBefore, CancellationToken cancellationToken = default) {
        lock(_rows) {
            foreach(var stale in _rows.Values.Where(r => r.UpdatedAt < updatedBefore).ToList()) {
                _rows.Remove(stale.TerminalId);
            }
        }

        return Task.CompletedTask;
    }
}
