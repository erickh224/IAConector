using System.Collections.Concurrent;
using System.Text.Json;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Copia en la base cada cambio de las delegaciones para retomarlas tras un reinicio. Solo escribe lo que cambió
/// desde la última vez; si la base falla, lo pendiente queda en memoria y sale en la próxima escritura. Las que
/// terminan quedan marcadas con su fecha de fin y se borran pasado <see cref="EndedRetention"/>.
/// </summary>
internal sealed class HerdrDelegationJournal {

    public static readonly TimeSpan EndedRetention = TimeSpan.FromDays(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<string, string> _saved = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, StoredHerdrDelegation> _unsaved = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _flushGate = new(1, 1);
    private bool _storeDown;

    public HerdrDelegationJournal(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger logger) {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Las delegaciones en curso y las terminadas hace poco; null si la base no respondió.</summary>
    public async Task<IReadOnlyList<StoredHerdrDelegation>?> LoadAsync(CancellationToken cancellationToken) {
        try {
            var since = _timeProvider.GetUtcNow() - EndedRetention;
            using var scope = _scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IHerdrDelegationStore>();
            await store.PurgeEndedAsync(since, cancellationToken);
            var stored = await store.LoadAsync(since, cancellationToken);
            foreach(var active in stored.Where(d => d.EndedAt == null)) {
                _saved[active.Id] = Fingerprint(active);
            }

            return stored;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning("No pude cargar las delegaciones guardadas ({Error}); lo reintento en el próximo ciclo.", ex.Message);
            return null;
        }
    }

    /// <summary>Guarda las que cambiaron; las que ya no siguen (<paramref name="isActive"/> false) quedan como terminadas.</summary>
    public async Task SaveAsync(IEnumerable<HerdrDelegation> delegations, Func<HerdrDelegation, bool> isActive, CancellationToken cancellationToken) {
        var now = _timeProvider.GetUtcNow();
        foreach(var delegation in delegations.DistinctBy(d => d.Id)) {
            var active = isActive(delegation);
            if(!active && !_saved.ContainsKey(delegation.Id) && !_unsaved.ContainsKey(delegation.Id)) {
                continue;
            }

            var stored = delegation.ToStored(active ? null : now);
            if(_saved.TryGetValue(delegation.Id, out var last) && last == Fingerprint(stored)) {
                continue;
            }

            _unsaved[delegation.Id] = stored;
        }

        await FlushAsync(cancellationToken);
    }

    public async Task FlushAsync(CancellationToken cancellationToken) {
        if(_unsaved.IsEmpty) {
            return;
        }

        await _flushGate.WaitAsync(cancellationToken);
        try {
            using var scope = _scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IHerdrDelegationStore>();
            foreach(var pending in _unsaved.ToArray()) {
                await store.SaveAsync(pending.Value, cancellationToken);
                _unsaved.TryRemove(pending);
                if(pending.Value.EndedAt == null) {
                    _saved[pending.Key] = Fingerprint(pending.Value);
                } else {
                    _saved.TryRemove(pending.Key, out _);
                }
            }

            if(_storeDown) {
                _storeDown = false;
                _logger.LogInformation("La base volvió a responder: las delegaciones se guardan de nuevo.");
            }
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            if(!_storeDown) {
                _storeDown = true;
                _logger.LogWarning("No pude guardar las delegaciones ({Error}): siguen en memoria y las guardo cuando la base responda.", ex.Message);
            }
        } finally {
            _flushGate.Release();
        }
    }

    private static string Fingerprint(StoredHerdrDelegation stored) {
        return JsonSerializer.Serialize(stored);
    }
}
