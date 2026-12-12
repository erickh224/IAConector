namespace IAConector.Application.Options;

public sealed class AgentJobProcessorOptions {
    public const string SectionName = "AgentJobProcessor";

    public int PollingIntervalSeconds { get; set; } = 2;

    public int LeaseDurationMinutes { get; set; } = 15;

    public int ReapEveryNEmptyPolls { get; set; } = 30;

    public int MaxConcurrency { get; set; } = 4;
}
