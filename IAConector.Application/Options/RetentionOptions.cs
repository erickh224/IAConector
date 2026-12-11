namespace IAConector.Application.Options;

public sealed class RetentionOptions {
    public const string SectionName = "Retention";

    public int Days { get; set; } = 7;
}
