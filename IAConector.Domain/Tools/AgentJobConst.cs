namespace IAConector.Domain.Tools;

/// <summary>Estados de un <c>AgentJob</c> en la cola durable.</summary>
public static class AgentJobStatus {
    public const string Queued = "queued";
    public const string Running = "running";
    public const string Completed = "completed";
    public const string Failed = "failed";
}
