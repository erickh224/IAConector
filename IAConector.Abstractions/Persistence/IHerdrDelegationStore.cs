using IAConector.Abstractions.Chat;

namespace IAConector.Abstractions.Persistence;

/// <summary>
/// Una instrucción enviada a una sesión de herdr, guardada para que un reinicio del bot no pierda su seguimiento,
/// sus botones de permiso ni su aviso final. <see cref="EndedAt"/> marca las que ya terminaron: se conservan un
/// tiempo para reconocer sus botones viejos.
/// </summary>
public sealed record StoredHerdrDelegation {
    public const int MaxSessionNameChars = 128;

    public required string Id { get; init; }
    public string TerminalId { get; init; } = string.Empty;
    public required string PaneId { get; init; }
    public required string SessionName { get; init; }
    public int Number { get; init; }
    public required string Instruction { get; init; }
    public required ChatChannel Channel { get; init; }
    public required string ConversationId { get; init; }
    public required string UserId { get; init; }

    /// <summary>Mensaje del usuario al que responde el aviso final; null si no se conoce.</summary>
    public string? ReplyToMessageId { get; init; }
    public required string State { get; init; }
    public bool Direct { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? SentAt { get; init; }
    public DateTimeOffset? ResumedAt { get; init; }
    public long SentSeq { get; init; }
    public bool SawActivity { get; init; }
    public string? TranscriptFile { get; init; }
    public long TranscriptMark { get; init; }
    public int PromptVersion { get; init; }
    public string PermissionSignature { get; init; } = string.Empty;

    /// <summary>Tecla → texto del botón de la última pregunta de permiso.</summary>
    public IReadOnlyDictionary<string, string> PermissionChoices { get; init; } = new Dictionary<string, string>();

    public string? PendingNotice { get; init; }
    public int DeliveryAttempts { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
}

public interface IHerdrDelegationStore {
    /// <summary>Las delegaciones en curso y las terminadas desde <paramref name="endedSince"/>.</summary>
    Task<IReadOnlyList<StoredHerdrDelegation>> LoadAsync(DateTimeOffset endedSince, CancellationToken cancellationToken = default);

    /// <summary>Crea o reemplaza la delegación por su id.</summary>
    Task SaveAsync(StoredHerdrDelegation delegation, CancellationToken cancellationToken = default);

    Task PurgeEndedAsync(DateTimeOffset endedBefore, CancellationToken cancellationToken = default);
}
