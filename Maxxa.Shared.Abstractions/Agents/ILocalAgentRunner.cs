namespace Maxxa.Shared.Abstractions.Agents;

/// <summary>Corre una tarea de código real (Claude Code headless) en un repo local y streamea su progreso.</summary>
public interface ILocalAgentRunner {
    IAsyncEnumerable<AgentEvent> RunAsync(AgentTaskRequest request, CancellationToken cancellationToken = default);
}
