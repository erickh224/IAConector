using System.Text.Json.Serialization;

namespace IAConector.Abstractions.LocalControl;

public sealed record LocalControlRequest {
    [JsonRequired]
    public int V { get; init; } = LocalControlProtocol.Version;

    public string? Id { get; init; }

    public string? Op { get; init; }

    public string? Token { get; init; }

    public string? Pin { get; init; }

    public string? NewPin { get; init; }

    public Guid? PersonId { get; init; }

    public string? Role { get; init; }

    public string? Kind { get; init; }

    public string? PairingId { get; init; }
}

public sealed class LocalControlResponse {
    public int V { get; init; } = LocalControlProtocol.Version;

    public string? Id { get; init; }

    public bool Ok { get; init; }

    public LocalControlError? Error { get; init; }

    public BotStatusInfo? Status { get; init; }

    public PinStateInfo? Pin { get; init; }

    public AdminSessionInfo? Session { get; init; }

    public IReadOnlyList<AccessPersonInfo>? People { get; init; }

    public AccessPersonInfo? Person { get; init; }

    public PairingInfo? Pairing { get; init; }

    public static LocalControlResponse Success(string? id) {
        return new LocalControlResponse { Id = id, Ok = true };
    }

    public static LocalControlResponse Failure(string? id, string code, string message, int? attemptsLeft = null, int? retryAfterSeconds = null) {
        return new LocalControlResponse {
            Id = id,
            Ok = false,
            Error = new LocalControlError(code, message, attemptsLeft, retryAfterSeconds)
        };
    }
}

public sealed record LocalControlError(string Code, string Message, int? AttemptsLeft = null, int? RetryAfterSeconds = null);

public sealed record BotStatusInfo(
    string Version,
    int ProcessId,
    DateTimeOffset StartedAt,
    long UptimeSeconds,
    TelegramStatusInfo Telegram,
    HerdrStatusInfo Herdr,
    ControllerStatusInfo Controller,
    int PendingRequests,
    bool AdminPinConfigured,
    LastErrorInfo? LastError);

public sealed record TelegramStatusInfo(string Mode, bool? Connected, DateTimeOffset? LastContactAt);

public sealed record HerdrStatusInfo(bool Enabled, bool? Reachable, int? Sessions, string? Error);

public sealed record ControllerStatusInfo(bool Enabled, string Name, string State);

public sealed record LastErrorInfo(DateTimeOffset At, string Summary);

public sealed record PinStateInfo(bool Configured, DateTimeOffset? LockedUntil);

public sealed record AdminSessionInfo(string Token, DateTimeOffset ExpiresAt, int IdleMinutes);

public sealed record AccessPersonInfo(
    Guid Id,
    string? Name,
    string? Username,
    string Channel,
    string ExternalUserId,
    string? Role,
    string State,
    DateTime? LastSeenAt,
    bool IsOwner);

public sealed record PairingInfo(
    string Id,
    string Kind,
    string State,
    string? Link,
    DateTimeOffset ExpiresAt,
    PairedOwnerInfo? Owner,
    PairedGroupInfo? Group,
    bool RestartRequired,
    string Message);

public sealed record PairedOwnerInfo(string UserId, string? Name, string? Username);

public sealed record PairedGroupInfo(string ChatId, string? Title, bool TopicsEnabled, bool IsAdmin, IReadOnlyList<string> MissingRights, bool Saved);

public static class PairingKinds {
    public const string Owner = "owner";
    public const string Group = "group";
}

public static class PairingStates {
    public const string Waiting = "waiting";
    public const string NeedsTopics = "needs_topics";
    public const string NeedsRights = "needs_rights";
    public const string Done = "done";
    public const string Expired = "expired";
    public const string Cancelled = "cancelled";
    public const string Error = "error";

    public static bool IsFinal(string state) {
        return state is Done or Expired or Cancelled or Error;
    }
}

public static class TelegramAdminRights {
    public const string ManageTopics = "manage_topics";
    public const string DeleteMessages = "delete_messages";
}

public static class TelegramModes {
    public const string Disabled = "disabled";
    public const string Polling = "polling";
    public const string Webhook = "webhook";
}

public static class ControllerStates {
    public const string Disabled = "disabled";
    public const string Open = "open";
    public const string Missing = "missing";
    public const string Unavailable = "unavailable";
}
