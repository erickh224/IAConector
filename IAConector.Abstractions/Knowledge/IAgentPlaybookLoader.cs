namespace IAConector.Abstractions.Knowledge;

public interface IAgentPlaybookLoader {
    Task<string> LoadSystemInstructionsAsync(CancellationToken cancellationToken = default);
}
