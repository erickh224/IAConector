namespace IAConector.Abstractions.Ai;

public enum ClaudeApiFailure {
    NotConfigured,

    Billing,

    Authentication,

    PermissionDenied,

    RateLimited,

    Overloaded,

    ServiceError,

    Other
}

public sealed class ClaudeApiException : InvalidOperationException {

    public ClaudeApiException(ClaudeApiFailure failure, string message, int? statusCode = null, string? errorType = null, string? requestId = null)
        : base(message) {
        Failure = failure;
        StatusCode = statusCode;
        ErrorType = errorType;
        RequestId = requestId;
    }

    public ClaudeApiFailure Failure { get; }

    public int? StatusCode { get; }

    public string? ErrorType { get; }

    public string? RequestId { get; }
}
