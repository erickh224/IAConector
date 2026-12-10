using IAConector.Abstractions.Chat;

namespace IAConector.Application.Modules.HerdrSessions;

public sealed record HerdrRequester(ChatChannel Channel, string ConversationId, string UserId);

public sealed record HerdrDelegationTicket(string Id, HerdrSession Session, bool Queued, int QueuePosition);

public sealed record HerdrDelegationSnapshot(string Id, int Number, string SessionName, string PaneId, string State, string Instruction, TimeSpan Age, string TerminalId = "");

public sealed record HerdrButtonOutcome(string Ack, string? ReplacementText);

public sealed record HerdrCreatedSession(string PaneId, string Label, string Cwd, string? QueuedDelegationId);

internal enum HerdrDelegationState {
    Queued,
    Sent,
    Blocked,

    /// <summary>Terminó y su aviso final espera salir: se reintenta hasta entregarlo y solo entonces se olvida.</summary>
    Finished
}

internal sealed class HerdrDelegation {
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

    public string? TranscriptFile { get; set; }

    /// <summary>Tamaño del transcript al enviar: la respuesta es lo que se escribió desde ahí.</summary>
    public long TranscriptMark { get; set; }

    /// <summary>Aviso final por entregar mientras está en <see cref="HerdrDelegationState.Finished"/>.</summary>
    public string? PendingNotice { get; set; }

    public int DeliveryAttempts { get; set; }

    public DateTimeOffset? NextDeliveryAt { get; set; }

    /// <summary>Intentos fallidos seguidos de mandar la pregunta de permiso; con cada uno se espera más antes del siguiente.</summary>
    public int PresentAttempts { get; set; }

    public DateTimeOffset? NextPresentAt { get; set; }

    /// <summary>Desde cuándo el agente se ve quieto (idle o done) en este turno.</summary>
    public DateTimeOffset? IdleSince { get; set; }

    /// <summary>Relecturas del transcript que aún no traía la respuesta.</summary>
    public int EmptyAnswerReads { get; set; }
}

public static class HerdrDelegationButtons {
    public const string Prefix = "hd:";
}
