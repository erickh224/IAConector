using System.Globalization;
using IAConector.Application.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Services.ResponseEnrichment;

public sealed class ResponseDateLocalizer : IResponseDateLocalizer {
    private const string _formatIso8601WithOffset = "yyyy-MM-ddTHH:mm:ss.fffffffzzz";
    private readonly RegionalSettingsOptions _options;

    public ResponseDateLocalizer(IOptions<RegionalSettingsOptions> options) {
        _options = options.Value;
    }

    public string TimeZoneId => _options.TimeZoneId;

    public string ToLocalIso8601(DateTime utc) {
        var timeZone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        var normalizedUtc = utc.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(utc, DateTimeKind.Utc)
            : utc.ToUniversalTime();
        var local = TimeZoneInfo.ConvertTimeFromUtc(normalizedUtc, timeZone);
        return local.ToString(_formatIso8601WithOffset, CultureInfo.InvariantCulture);
    }

    public string? ToLocalIso8601Nullable(DateTime? utc) {
        return utc.HasValue ? ToLocalIso8601(utc.Value) : null;
    }
}
