using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Por sesión (su terminal), hasta qué byte de su transcript ya llegó a su tema, para que el espejo no repita ni
/// pierda turnos tras un reinicio y nunca reenvíe uno que ya avisó una delegación:
/// <list type="bullet">
/// <item>Al enviar una instrucción, la delegación reclama el transcript desde donde estaba (<see cref="Claim"/>). El
/// espejo reenvía lo anterior a ese byte y no pasa de ahí mientras la delegación siga.</item>
/// <item>Al avisar el final, la delegación libera hasta donde llegó lo que avisó (<see cref="Release"/>): el espejo
/// salta ese tramo cuando lo alcanza.</item>
/// <item>La marca avanza solo cuando el envío salió (<see cref="Advance"/>). Una sesión que se ve por primera vez
/// empieza en el final del archivo; una que cambia de transcript (/clear), en su comienzo.</item>
/// <item>Un reclamo guardado que ninguna delegación retomó tras reiniciar (<see cref="ReleaseStoredClaims"/>), o que
/// lleva demasiado abierto, se libera al final del primer turno que reclamó: es el que avisó su delegación, y los
/// turnos escritos después en la terminal se siguen reenviando.</item>
/// </list>
/// Se guarda en la base fuera de los ciclos y con tiempo acotado. Si la base no carga tras unos intentos, sigue sin lo
/// guardado: puede perder los turnos del corte, pero no repetirlos.
/// </summary>
internal sealed class HerdrTranscriptMarks {

    public static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    private const int MaxLoadAttempts = 3;
    private static readonly TimeSpan PurgeInterval = TimeSpan.FromHours(6);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrTranscriptMarks> _logger;
    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly HashSet<string> _dirty = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _storeGate = new(1, 1);
    private volatile bool _loaded;
    private int _loadAttempts;
    private bool _storeDown;
    private DateTimeOffset _nextPurgeAt = DateTimeOffset.MinValue;

    public HerdrTranscriptMarks(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<HerdrTranscriptMarks> logger) {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public bool IsLoaded => _loaded;

    /// <summary>Una delegación envió su instrucción: lo que el transcript tenga desde <paramref name="from"/> lo avisa ella.</summary>
    public void Claim(string key, string? file, long from) {
        if(file == null || key.Length == 0) {
            return;
        }

        lock(_lock) {
            if(!_entries.TryGetValue(key, out var entry) || entry.File != file) {
                entry = new Entry { File = file, Mark = from, MarkKnown = _loaded };
                _entries[key] = entry;
            }

            entry.ClaimFrom = entry.ClaimFrom is { } earlier ? Math.Min(earlier, from) : from;
            entry.ClaimTo = null;
            entry.ClaimedAt = _timeProvider.GetUtcNow();
            entry.StoredClaim = false;
            Touch(key, entry);
        }
    }

    /// <summary>La delegación terminó y avisó hasta <paramref name="to"/>: el espejo sigue desde ahí.</summary>
    public void Release(string key, string? file, long to) {
        if(file == null) {
            return;
        }

        lock(_lock) {
            if(!_entries.TryGetValue(key, out var entry) || entry.File != file || entry.ClaimFrom is not { } from) {
                return;
            }

            ResolveClaim(entry, from, to);
            Touch(key, entry);
        }
    }

    /// <summary>
    /// Qué le queda por reenviar a la sesión en <paramref name="file"/>, o null si las marcas guardadas aún no cargan.
    /// Un reclamo abierto hace más de <paramref name="staleClaimAfter"/> se da por liberado: su delegación ya no lo hará.
    /// </summary>
    public HerdrMirrorWindow? Window(string key, string file, Func<long> initialMark, TimeSpan staleClaimAfter) {
        if(!_loaded) {
            return null;
        }

        lock(_lock) {
            var now = _timeProvider.GetUtcNow();
            if(!_entries.TryGetValue(key, out var entry)) {
                entry = new Entry { File = file, Mark = initialMark(), MarkKnown = true };
                _entries[key] = entry;
                Touch(key, entry);
            } else if(entry.File != file) {
                entry.File = file;
                entry.Mark = 0;
                entry.MarkKnown = true;
                ClearClaim(entry);
                Touch(key, entry);
            }

            if(entry is { ClaimFrom: { } claimFrom, ClaimTo: null, ClaimedAt: { } claimedAt } && now - claimedAt > staleClaimAfter) {
                entry.ClaimTo = ClaudeTranscript.FirstTurnEnd(file, claimFrom);
                Touch(key, entry);
            }

            if(entry is { ClaimFrom: { } from, ClaimTo: { } to } && entry.Mark >= from) {
                entry.Mark = Math.Max(entry.Mark, to);
                ClearClaim(entry);
                Touch(key, entry);
            }

            return new HerdrMirrorWindow(entry.Mark, entry.ClaimFrom, entry.ClaimTo != null);
        }
    }

    /// <summary>Lo anterior a <paramref name="to"/> ya llegó al tema.</summary>
    public void Advance(string key, string file, long to) {
        lock(_lock) {
            if(!_entries.TryGetValue(key, out var entry) || entry.File != file || to <= entry.Mark) {
                return;
            }

            entry.Mark = to;
            if(entry is { ClaimFrom: { } from, ClaimTo: { } covered } && to >= from) {
                entry.Mark = Math.Max(to, covered);
                ClearClaim(entry);
            }

            Touch(key, entry);
        }
    }

    /// <summary>
    /// Las delegaciones guardadas ya se retomaron y volvieron a reclamar lo suyo: un reclamo guardado que nadie retomó
    /// es de una delegación que terminó sin que su liberación llegara a la base.
    /// </summary>
    public void ReleaseStoredClaims() {
        lock(_lock) {
            foreach(var (key, entry) in _entries.Where(e => e.Value.StoredClaim).ToList()) {
                entry.StoredClaim = false;
                if(entry is { ClaimFrom: { } from, ClaimTo: null }) {
                    ResolveClaim(entry, from, ClaudeTranscript.FirstTurnEnd(entry.File, from));
                    Touch(key, entry);
                }
            }
        }
    }

    public async Task EnsureLoadedAsync(TimeSpan budget, CancellationToken cancellationToken) {
        if(_loaded) {
            return;
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(budget);
        try {
            await _storeGate.WaitAsync(limit.Token);
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            return;
        }

        try {
            if(_loaded) {
                return;
            }

            using var scope = _scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetService<IHerdrTranscriptMarkStore>();
            var stored = store == null ? [] : await store.LoadAsync(limit.Token);
            Merge(stored);
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            if(++_loadAttempts >= MaxLoadAttempts) {
                _logger.LogWarning("No pude cargar hasta dónde se reenvió cada sesión ({Error}): el espejo sigue sin eso y puede saltarse los turnos de mientras el bot estuvo apagado.", ex.Message);
                Merge([]);
            }
        } finally {
            _storeGate.Release();
        }
    }

    /// <summary>Escribe lo que cambió sin esperar más de <paramref name="budget"/>; lo que no alcance queda para el ciclo siguiente.</summary>
    public async Task FlushAsync(TimeSpan budget, CancellationToken cancellationToken) {
        List<StoredTranscriptMark> pending;
        lock(_lock) {
            if(!_loaded || _dirty.Count == 0) {
                return;
            }

            pending = _dirty.Where(_entries.ContainsKey).Select(key => ToStored(key, _entries[key])).ToList();
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(budget);
        try {
            await _storeGate.WaitAsync(limit.Token);
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            return;
        }

        try {
            using var scope = _scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetService<IHerdrTranscriptMarkStore>();
            if(store == null) {
                Saved(pending);
                return;
            }

            foreach(var mark in pending) {
                await store.SaveAsync(mark, limit.Token);
                Saved([mark]);
            }

            await PurgeIfDueAsync(store, limit.Token);
            if(_storeDown) {
                _storeDown = false;
                _logger.LogInformation("La base volvió a guardar hasta dónde se reenvió cada sesión.");
            }
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            if(!_storeDown) {
                _storeDown = true;
                _logger.LogWarning("No pude guardar hasta dónde se reenvió cada sesión ({Error}); lo reintento en los ciclos siguientes.", ex.Message);
            }
        } finally {
            _storeGate.Release();
        }
    }

    private async Task PurgeIfDueAsync(IHerdrTranscriptMarkStore store, CancellationToken cancellationToken) {
        var now = _timeProvider.GetUtcNow();
        if(now < _nextPurgeAt) {
            return;
        }

        _nextPurgeAt = now + PurgeInterval;
        await store.PurgeAsync(now - Retention, cancellationToken);
    }

    private void Merge(IReadOnlyList<StoredTranscriptMark> stored) {
        lock(_lock) {
            foreach(var row in stored) {
                if(!_entries.TryGetValue(row.TerminalId, out var entry)) {
                    _entries[row.TerminalId] = new Entry {
                        File = row.TranscriptFile,
                        Mark = row.Mark,
                        MarkKnown = true,
                        ClaimFrom = row.ClaimFrom,
                        ClaimTo = row.ClaimTo,
                        ClaimedAt = row.ClaimedAt,
                        StoredClaim = row is { ClaimFrom: not null, ClaimTo: null }
                    };
                } else if(entry.File == row.TranscriptFile && !entry.MarkKnown) {
                    entry.Mark = Math.Min(entry.Mark, row.Mark);
                    entry.ClaimFrom = row.ClaimFrom is { } older && older < entry.ClaimFrom ? older : entry.ClaimFrom;
                }
            }

            foreach(var entry in _entries.Values) {
                entry.MarkKnown = true;
            }

            _loaded = true;
        }
    }

    private void Saved(IReadOnlyList<StoredTranscriptMark> saved) {
        lock(_lock) {
            foreach(var mark in saved) {
                if(_entries.TryGetValue(mark.TerminalId, out var entry) && ToStored(mark.TerminalId, entry) == mark) {
                    _dirty.Remove(mark.TerminalId);
                }
            }
        }
    }

    private void Touch(string key, Entry entry) {
        entry.UpdatedAt = _timeProvider.GetUtcNow();
        _dirty.Add(key);
    }

    /// <summary>Lo reclamado desde <paramref name="from"/> ya se avisó hasta <paramref name="to"/>: el espejo lo salta al llegar ahí.</summary>
    private static void ResolveClaim(Entry entry, long from, long to) {
        if(entry.Mark >= from) {
            entry.Mark = Math.Max(entry.Mark, to);
            ClearClaim(entry);
        } else {
            entry.ClaimTo = Math.Max(from, to);
        }
    }

    private static void ClearClaim(Entry entry) {
        entry.ClaimFrom = null;
        entry.ClaimTo = null;
        entry.ClaimedAt = null;
    }

    private static StoredTranscriptMark ToStored(string key, Entry entry) {
        return new StoredTranscriptMark {
            TerminalId = key,
            TranscriptFile = entry.File,
            Mark = entry.Mark,
            ClaimFrom = entry.ClaimFrom,
            ClaimTo = entry.ClaimTo,
            ClaimedAt = entry.ClaimedAt,
            UpdatedAt = entry.UpdatedAt
        };
    }

    private sealed class Entry {
        public required string File { get; set; }
        public long Mark { get; set; }

        /// <summary>False mientras la marca solo la puso un reclamo antes de cargar la base: la guardada manda.</summary>
        public bool MarkKnown { get; set; }

        public long? ClaimFrom { get; set; }
        public long? ClaimTo { get; set; }
        public DateTimeOffset? ClaimedAt { get; set; }

        /// <summary>El reclamo abierto vino de la base y ninguna delegación de este proceso lo volvió a hacer.</summary>
        public bool StoredClaim { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }
    }
}

/// <param name="Mark">Desde dónde leer lo que falta reenviar.</param>
/// <param name="ClaimFrom">Desde dónde avisa una delegación: el espejo lee solo hasta ahí.</param>
/// <param name="ClaimReleased">Esa delegación ya avisó: al llegar a <paramref name="ClaimFrom"/>, el espejo salta su tramo.</param>
internal sealed record HerdrMirrorWindow(long Mark, long? ClaimFrom, bool ClaimReleased);
