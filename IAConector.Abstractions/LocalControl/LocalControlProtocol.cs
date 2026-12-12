using System.Text.Json;
using System.Text.Json.Serialization;

namespace IAConector.Abstractions.LocalControl;

public static class LocalControlProtocol {
    public const int Version = 1;

    public const int MaxRequestBytes = 64 * 1024;

    public const int MaxResponseBytes = 1024 * 1024;

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web) {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        AllowTrailingCommas = false,
        ReadCommentHandling = JsonCommentHandling.Disallow
    };
}

public static class LocalControlOperations {
    public const string Ping = "ping";
    public const string Status = "status";
    public const string PinStatus = "pin.status";
    public const string PinSet = "pin.set";
    public const string PinVerify = "pin.verify";
    public const string PinChange = "pin.change";
    public const string SessionEnd = "session.end";
    public const string PeopleList = "people.list";
    public const string PeoplePending = "people.pending";
    public const string AccessApprove = "access.approve";
    public const string AccessRole = "access.role";
    public const string AccessBlock = "access.block";
    public const string AccessUnblock = "access.unblock";
    public const string PairingStart = "pairing.start";
    public const string PairingStatus = "pairing.status";
    public const string PairingCancel = "pairing.cancel";
}

public static class LocalControlErrorCodes {
    public const string BadRequest = "bad_request";
    public const string TooLarge = "too_large";
    public const string UnsupportedVersion = "unsupported_version";
    public const string UnknownOperation = "unknown_operation";
    public const string Unauthorized = "unauthorized";
    public const string PinNotSet = "pin_not_set";
    public const string PinAlreadySet = "pin_already_set";
    public const string PinInvalid = "pin_invalid";
    public const string PinWrong = "pin_wrong";
    public const string PinLocked = "pin_locked";
    public const string PinUnreadable = "pin_unreadable";
    public const string NotFound = "not_found";
    public const string Protected = "protected";
    public const string InvalidState = "invalid_state";
    public const string InvalidRole = "invalid_role";
    public const string Unchanged = "unchanged";
    public const string PairingUnavailable = "pairing_unavailable";
    public const string Internal = "internal";
}
