using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;

namespace IAConector.Application.Modules.HerdrSessions;

public sealed record HerdrRequester(ChatChannel Channel, string ConversationId, string UserId, string? MessageId = null);

public sealed record HerdrDelegationTicket(string Id, HerdrSession Session, bool Queued, int QueuePosition);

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

public sealed record HerdrButtonOutcome(string Ack, string? ReplacementText, IReadOnlyList<ChatButton>? ReplacementButtons = null);

public sealed record HerdrCreatedSession(string PaneId, string Label, string Cwd, string? QueuedDelegationId);

internal enum HerdrDelegationState {
    Queued,

    Typing,

    Sent,
    Blocked,

    Finished
}

internal sealed record HerdrReplyFiles(string Answer, string? SessionFolder);

internal sealed record QueuedReplyFiles(string Origin, ChatChannel Channel, string ConversationId, HerdrReplyFiles Files);

internal sealed class HerdrDelegation {
    private int _delivering;

    public required string Id { get; init; }

    public required string PaneId { get; set; }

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

    public bool IsWatch => Instruction.Length == 0;

    public string? TranscriptFile { get; set; }

    /// <summary>Tamaño del transcript al enviar: la respuesta es lo que se escribió desde ahí.</summary>
    public long TranscriptMark { get; set; }

    public string? PendingNotice { get; set; }

    public int DeliveryAttempts { get; set; }

    public int DeliveredParts { get; set; }

    public HerdrReplyFiles? ReplyFiles { get; set; }

    public IReadOnlyList<ChatButton> TurnButtons { get; set; } = [];

    public DateTimeOffset? NextDeliveryAt { get; set; }

    public int PresentAttempts { get; set; }

    public DateTimeOffset? NextPresentAt { get; set; }

    public long? PresentedSeq { get; set; }

    public int SharedVersion { get; set; }

    public DateTimeOffset? IdleSince { get; set; }

    public int EmptyAnswerReads { get; set; }

    public bool TryBeginDelivery() {
        return Interlocked.CompareExchange(ref _delivering, 1, 0) == 0;
    }

    public void EndDelivery() {
        Volatile.Write(ref _delivering, 0);
    }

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
