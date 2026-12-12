using System.Text.Json;
using IAConector.Abstractions.Ai;

namespace IAConector.Infra.Anthropic;

public static class ClaudeApiErrors {

    public const string RequestIdHeader = "request-id";

    private const string _spendLimitCode = "enforced_spend_limit_reached";
    private const string _lowCreditPhrase = "credit balance";

    public static ClaudeApiException NotConfigured() {
        return new ClaudeApiException(ClaudeApiFailure.NotConfigured, "Anthropic:ApiKey is not configured.");
    }

    public static ClaudeApiException FromResponse(int statusCode, string responseBody, string? requestIdHeader) {
        var (errorType, errorCode, message, bodyRequestId) = ReadBody(responseBody);
        var requestId = string.IsNullOrWhiteSpace(requestIdHeader) ? bodyRequestId : requestIdHeader.Trim();
        var failure = Classify(statusCode, errorType, errorCode, message);
        return new ClaudeApiException(failure, $"Claude API error ({statusCode}): {responseBody}", statusCode, errorType, requestId);
    }

    public static ClaudeApiFailure Classify(int statusCode, string? errorType, string? errorCode, string? message) {
        var lowCredit = errorType == "invalid_request_error" && message?.Contains(_lowCreditPhrase, StringComparison.OrdinalIgnoreCase) == true;
        if(lowCredit || statusCode == 402 || errorType == "billing_error" || errorCode == _spendLimitCode) {
            return ClaudeApiFailure.Billing;
        }

        return (statusCode, errorType) switch {
            (401, _) or (_, "authentication_error") => ClaudeApiFailure.Authentication,
            (403, _) or (_, "permission_error") => ClaudeApiFailure.PermissionDenied,
            (429, _) or (_, "rate_limit_error") => ClaudeApiFailure.RateLimited,
            (529, _) or (_, "overloaded_error") => ClaudeApiFailure.Overloaded,
            (>= 500, _) or (_, "api_error") or (_, "timeout_error") => ClaudeApiFailure.ServiceError,
            _ => ClaudeApiFailure.Other
        };
    }

    private static (string? Type, string? Code, string? Message, string? RequestId) ReadBody(string responseBody) {
        if(string.IsNullOrWhiteSpace(responseBody)) {
            return (null, null, null, null);
        }

        try {
            using var document = JsonDocument.Parse(responseBody);
            var root = document.RootElement;
            if(root.ValueKind != JsonValueKind.Object) {
                return (null, null, null, null);
            }

            var requestId = ReadString(root, "request_id");
            if(!root.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object) {
                return (null, null, null, requestId);
            }

            var code = error.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Object ? ReadString(details, "error_code") : null;
            return (ReadString(error, "type"), code, ReadString(error, "message"), requestId);
        } catch(JsonException) {
            return (null, null, null, null);
        }
    }

    private static string? ReadString(JsonElement element, string property) {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
