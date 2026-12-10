using System.Collections.Concurrent;
using System.Text.Json;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Copia en la base cada cambio de las delegaciones para retomarlas tras un reinicio. Solo escribe lo que cambió
/// desde la última vez; si la base falla o tarda, lo pendiente queda en memoria y sale en la próxima escritura. Las
/// que terminan quedan marcadas con su fecha de fin y se borran pasado <see cref="EndedRetention"/>.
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
    private bool _loadFailing;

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

            if(_loadFailing) {
                _loadFailing = false;
                _logger.LogInformation("Pude cargar las delegaciones guardadas.");
            }

            return stored;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            if(_loadFailing) {
                _logger.LogDebug("Sigo sin poder cargar las delegaciones guardadas: {Error}", ex.Message);
            } else {
                _loadFailing = true;
                _logger.LogWarning("No pude cargar las delegaciones guardadas ({Error}); lo sigo reintentando y aviso cuando lo logre.", ex.Message);
            }

            return null;
        }
    }

    /// <summary>Anota lo que cambió, sin escribir; las que ya no siguen (<paramref name="isActive"/> false) quedan como terminadas.</summary>
    public void Stage(IEnumerable<HerdrDelegation> delegations, Func<HerdrDelegation, bool> isActive) {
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
    }

    /// <summary>
    /// Escribe lo anotado sin hacer esperar a nadie más de <paramref name="budget"/>, contando la espera a otra escritura
    /// en curso: lo que no alcance queda para la próxima. Una base caída no frena el seguimiento de las delegaciones.
    /// </summary>
    public async Task FlushAsync(TimeSpan budget, CancellationToken cancellationToken) {
        if(_unsaved.IsEmpty) {
            return;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(budget);
        try {
            await _flushGate.WaitAsync(limit.Token);
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            return;
        }

        try {
            await WriteUnsavedAsync(limit.Token);
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogDebug("La base tardó más de {Budget} en guardar las delegaciones; queda para el próximo ciclo.", budget);
        } finally {
            _flushGate.Release();
        }
    }

    private async Task WriteUnsavedAsync(CancellationToken cancellationToken) {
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
        }
    }

    private static string Fingerprint(StoredHerdrDelegation stored) {
        return JsonSerializer.Serialize(stored);
    }
}
