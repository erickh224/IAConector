using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;

namespace IAConector.Application.Modules.HerdrSessions;

/// <param name="MessageId">El mensaje que originó el pedido: la respuesta final va como respuesta a él. Null si no se conoce.</param>
public sealed record HerdrRequester(ChatChannel Channel, string ConversationId, string UserId, string? MessageId = null);

public sealed record HerdrDelegationTicket(string Id, HerdrSession Session, bool Queued, int QueuePosition);

/// <param name="Following">Su instrucción ya se envió (trabajando o esperando un permiso): la delegación muestra los diálogos de su sesión.</param>
/// <param name="IsWatch">Solo atiende un permiso de un turno escrito en la terminal: no avisa el fin de ese turno.</param>
/// <param name="Queued">Su instrucción espera en cola: aún no reclamó el transcript de su sesión.</param>
public sealed record HerdrDelegationSnapshot(
    string Id,
    int Number,
    string SessionName,
    string PaneId,
    string State,
    string Instruction,
    TimeSpan Age,
    string TerminalId = "",
    bool Following = true,
    bool IsWatch = false,
    bool Queued = false);

/// <param name="ReplacementButtons">Si está, el mensaje del botón queda con <paramref name="ReplacementText"/> y estos botones (una casilla marcada).</param>
public sealed record HerdrButtonOutcome(string Ack, string? ReplacementText, IReadOnlyList<ChatButton>? ReplacementButtons = null);

public sealed record HerdrCreatedSession(string PaneId, string Label, string Cwd, string? QueuedDelegationId);

internal enum HerdrDelegationState {
    Queued,

    /// <summary>
    /// Se guardó justo antes de escribirle la instrucción a la sesión. Si sigue así en el ciclo siguiente, el envío se
    /// cortó (el bot se cayó o herdr no respondió): se revisa si llegó antes de volver a escribirla.
    /// </summary>
    Typing,

    Sent,
    Blocked,

    /// <summary>Terminó y su aviso final espera salir: se reintenta hasta entregarlo y solo entonces se olvida.</summary>
    Finished
}

internal sealed record HerdrReplyFiles(string Answer, string? SessionFolder);

/// <param name="Origin">De quién es la respuesta, para el log: «la delegación abc» o «el turno de la sesión w1:p2».</param>
internal sealed record QueuedReplyFiles(string Origin, ChatChannel Channel, string ConversationId, HerdrReplyFiles Files);

internal sealed class HerdrDelegation {
    private int _delivering;

    public required string Id { get; init; }

    /// <summary>Dónde está la sesión ahora: se actualiza en cada ciclo, porque herdr recicla los pane_id.</summary>
    public required string PaneId { get; set; }

    /// <summary>Identidad de la sesión. Vacía en una sesión recién creada hasta que herdr la informa.</summary>
    public string TerminalId { get; set; } = string.Empty;

    public string Key => TerminalId.Length > 0 ? TerminalId : PaneId;

    public required string SessionName { get; init; }
    public required string Instruction { get; init; }
    public required HerdrRequester Requester { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public int Number { get; set; }
    public HerdrDelegationState State { get; set; } = HerdrDelegationState.Queued;
    public DateTimeOffset? SentAt { get; set; }
    public long SentSeq { get; set; }
    public bool SawActivity { get; set; }
    public DateTimeOffset? ResumedAt { get; set; }
    public Dictionary<string, string> PermissionChoices { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Sube con cada pregunta de permiso enviada: los botones de una versión anterior vencen.</summary>
    public int PromptVersion { get; set; }

    /// <summary>Firma de lo que se mostró con los botones: el diálogo reconocido o, si solo se mandó Enter/Esc, las líneas de pantalla.</summary>
    public string PermissionSignature { get; set; } = string.Empty;

    /// <summary>Escrito en el tema de la sesión: va tal cual al agente y su respuesta vuelve sin encabezado.</summary>
    public bool Direct { get; init; }

    /// <summary>
    /// Sin instrucción: el bot no le pidió nada a la sesión, solo atiende el permiso que pide un turno escrito en la
    /// terminal. No avisa el fin del turno (lo hace el espejo del transcript o, sin él, el aviso de la pantalla) y la
    /// responde quien pueda escribir en la sesión.
    /// </summary>
    public bool IsWatch => Instruction.Length == 0;

    public string? TranscriptFile { get; set; }

    /// <summary>Tamaño del transcript al enviar: la respuesta es lo que se escribió desde ahí.</summary>
    public long TranscriptMark { get; set; }

    /// <summary>Aviso final por entregar mientras está en <see cref="HerdrDelegationState.Finished"/>.</summary>
    public string? PendingNotice { get; set; }

    public int DeliveryAttempts { get; set; }

    /// <summary>Partes del aviso final que ya salieron en un intento cortado: el reintento manda solo las que faltan. Vive en memoria.</summary>
    public int DeliveredParts { get; set; }

    /// <summary>La respuesta final y la carpeta de la sesión, para mandar después del texto las imágenes y PDF que menciona. Vive en memoria.</summary>
    public HerdrReplyFiles? ReplyFiles { get; set; }

    public IReadOnlyList<ChatButton> TurnButtons { get; set; } = [];

    public DateTimeOffset? NextDeliveryAt { get; set; }

    /// <summary>Intentos fallidos seguidos de mandar la pregunta de permiso; con cada uno se espera más antes del siguiente.</summary>
    public int PresentAttempts { get; set; }

    public DateTimeOffset? NextPresentAt { get; set; }

    /// <summary>
    /// El StateSeq de la sesión cuando se mostró el diálogo. Si cambia y la sesión sigue bloqueada, la pregunta pudo
    /// responderse por fuera de los botones (/si, /k, la terminal) y llegar otra: se relee la pantalla. Vive en memoria.
    /// </summary>
    public long? PresentedSeq { get; set; }

    /// <summary>La versión de la pregunta que ya se copió al tema de la sesión, si la delegación se pidió en otra conversación. Vive en memoria.</summary>
    public int SharedVersion { get; set; }

    /// <summary>Desde cuándo el agente se ve quieto (idle o done) en este turno.</summary>
    public DateTimeOffset? IdleSince { get; set; }

    /// <summary>Relecturas del transcript que aún no traía la respuesta.</summary>
    public int EmptyAnswerReads { get; set; }

    /// <summary>Su aviso final se entrega sin el carril de la sesión: esto evita entregarlo dos veces a la vez.</summary>
    public bool TryBeginDelivery() {
        return Interlocked.CompareExchange(ref _delivering, 1, 0) == 0;
    }

    public void EndDelivery() {
        Volatile.Write(ref _delivering, 0);
    }

    /// <summary>Lo que se guarda: el nombre se recorta a su columna y los textos van sin caracteres nulos, que la base rechaza.</summary>
    public StoredHerdrDelegation ToStored(DateTimeOffset? endedAt = null) {
        var name = WithoutNul(SessionName);
        return new StoredHerdrDelegation {
            Id = Id,
            TerminalId = TerminalId,
            PaneId = PaneId,
            SessionName = name.Length > StoredHerdrDelegation.MaxSessionNameChars ? name[..StoredHerdrDelegation.MaxSessionNameChars] : name,
            Number = Number,
            Instruction = WithoutNul(Instruction),
            Channel = Requester.Channel,
            ConversationId = Requester.ConversationId,
            UserId = Requester.UserId,
            ReplyToMessageId = Requester.MessageId,
            State = State.ToString(),
            Direct = Direct,
            CreatedAt = CreatedAt,
            SentAt = SentAt,
            ResumedAt = ResumedAt,
            SentSeq = SentSeq,
            SawActivity = SawActivity,
            TranscriptFile = TranscriptFile,
            TranscriptMark = TranscriptMark,
            PromptVersion = PromptVersion,
            PermissionSignature = WithoutNul(PermissionSignature),
            PermissionChoices = new SortedDictionary<string, string>(PermissionChoices, StringComparer.Ordinal),
            PendingNotice = PendingNotice == null ? null : WithoutNul(PendingNotice),
            DeliveryAttempts = DeliveryAttempts,
            EndedAt = endedAt
        };
    }

    private static string WithoutNul(string text) {
        return text.Contains('\0') ? text.Replace("\0", string.Empty, StringComparison.Ordinal) : text;
    }

    public static HerdrDelegation FromStored(StoredHerdrDelegation stored) {
        return new HerdrDelegation {
            Id = stored.Id,
            TerminalId = stored.TerminalId,
            PaneId = stored.PaneId,
            SessionName = stored.SessionName,
            Number = stored.Number,
            Instruction = stored.Instruction,
            Requester = new HerdrRequester(stored.Channel, stored.ConversationId, stored.UserId, stored.ReplyToMessageId),
            State = Enum.TryParse<HerdrDelegationState>(stored.State, out var state) ? state : HerdrDelegationState.Queued,
            Direct = stored.Direct,
            CreatedAt = stored.CreatedAt,
            SentAt = stored.SentAt,
            ResumedAt = stored.ResumedAt,
            SentSeq = stored.SentSeq,
            SawActivity = stored.SawActivity,
            TranscriptFile = stored.TranscriptFile,
            TranscriptMark = stored.TranscriptMark,
            PromptVersion = stored.PromptVersion,
            PermissionSignature = stored.PermissionSignature,
            PermissionChoices = new Dictionary<string, string>(stored.PermissionChoices, StringComparer.OrdinalIgnoreCase),
            PendingNotice = stored.PendingNotice,
            DeliveryAttempts = stored.DeliveryAttempts
        };
    }
}

public static class HerdrDelegationButtons {
    public const string Prefix = "hd:";
}
