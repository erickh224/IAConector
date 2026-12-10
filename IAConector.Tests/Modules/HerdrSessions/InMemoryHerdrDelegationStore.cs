using IAConector.Abstractions.Persistence;

namespace IAConector.Tests.Modules.HerdrSessions;

internal sealed class InMemoryHerdrDelegationStore : IHerdrDelegationStore {
    private readonly Dictionary<string, StoredHerdrDelegation> _rows = new(StringComparer.Ordinal);

    public bool Fail { get; set; }

    public bool FailLoads { get; set; }

    public bool FailSaves { get; set; }

    /// <summary>Filas que la base rechaza siempre (por ejemplo, un valor que no cabe en su columna).</summary>
    public Func<StoredHerdrDelegation, bool>? Reject { get; set; }

    /// <summary>Mientras no se complete, cada escritura espera (o hasta que la cancelen).</summary>
    public TaskCompletionSource? Hang { get; set; }

    public int Saves { get; private set; }

    public IReadOnlyDictionary<string, StoredHerdrDelegation> Rows {
        get {
            lock(_rows) {
                return new Dictionary<string, StoredHerdrDelegation>(_rows);
            }
        }
    }

    public Task<IReadOnlyList<StoredHerdrDelegation>> LoadAsync(DateTimeOffset endedSince, CancellationToken cancellationToken = default) {
        ThrowIfFailing(FailLoads);
        lock(_rows) {
            return Task.FromResult<IReadOnlyList<StoredHerdrDelegation>>(
                _rows.Values.Where(r => r.EndedAt == null || r.EndedAt >= endedSince).OrderBy(r => r.CreatedAt).ToList());
        }
    }

    public async Task SaveAsync(StoredHerdrDelegation delegation, CancellationToken cancellationToken = default) {
        if(Hang is { } hang) {
            await hang.Task.WaitAsync(cancellationToken);
        }

        ThrowIfFailing(FailSaves);
        if(Reject?.Invoke(delegation) == true) {
            throw new InvalidOperationException("value too long for type character varying(128)");
        }

        lock(_rows) {
            _rows[delegation.Id] = delegation with { PermissionChoices = new Dictionary<string, string>(delegation.PermissionChoices) };
            Saves++;
        }
    }

    public Task PurgeEndedAsync(DateTimeOffset endedBefore, CancellationToken cancellationToken = default) {
        ThrowIfFailing(FailLoads);
        lock(_rows) {
            foreach(var id in _rows.Values.Where(r => r.EndedAt < endedBefore).Select(r => r.Id).ToList()) {
                _rows.Remove(id);
            }
        }

        return Task.CompletedTask;
    }

    private void ThrowIfFailing(bool failing) {
        if(Fail || failing) {
            throw new InvalidOperationException("La base no responde.");
        }
    }
}
