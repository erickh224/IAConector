namespace IAConector.Application.Services.ResponseEnrichment;

public interface IResponseDateLocalizer {
    string TimeZoneId { get; }
    string ToLocalIso8601(DateTime utc);
    string? ToLocalIso8601Nullable(DateTime? utc);
}
