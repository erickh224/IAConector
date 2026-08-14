namespace IAConector.Application.Options;

public sealed class RegionalSettingsOptions {
    public const string SectionName = "RegionalSettings";

    public string TimeZoneId { get; set; } = "America/Santiago";
}
