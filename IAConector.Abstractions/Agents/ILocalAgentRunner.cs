namespace IAConector.Abstractions.Agents;

public interface ILocalAgentRunner {
    IAsyncEnumerable<AgentEvent> RunAsync(AgentTaskRequest request, CancellationToken cancellationToken = default);
}
