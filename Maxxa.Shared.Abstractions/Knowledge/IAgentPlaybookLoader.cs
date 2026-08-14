namespace Maxxa.Shared.Abstractions.Knowledge;

public interface IAgentPlaybookLoader {
    Task<string> LoadSystemInstructionsAsync(CancellationToken cancellationToken = default);
}
