namespace IAConector.Abstractions.Persistence;

/// <summary>
/// Hasta qué byte del transcript de una sesión ya se reenvió a su tema, para que un reinicio no repita ni pierda
/// turnos. <see cref="ClaimFrom"/> marca el turno que reporta una delegación (desde ahí el espejo no reenvía);
/// <see cref="ClaimTo"/>, dónde terminó lo que ella avisó, o null mientras sigue en curso.
/// </summary>
public sealed record StoredTranscriptMark {
    public const int MaxTerminalIdChars = 60;
    public const int MaxTranscriptFileChars = 1024;

    public required string TerminalId { get; init; }
    public required string TranscriptFile { get; init; }
    public long Mark { get; init; }
    public long? ClaimFrom { get; init; }
    public long? ClaimTo { get; init; }
    public DateTimeOffset? ClaimedAt { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
}

public interface IHerdrTranscriptMarkStore {
    Task<IReadOnlyList<StoredTranscriptMark>> LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Crea o reemplaza la marca de la terminal.</summary>
    Task SaveAsync(StoredTranscriptMark mark, CancellationToken cancellationToken = default);

    /// <summary>Borra las marcas que no cambian desde <paramref name="updatedBefore"/>: sesiones que ya no existen.</summary>
    Task PurgeAsync(DateTimeOffset updatedBefore, CancellationToken cancellationToken = default);
}
