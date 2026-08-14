using IAConector.Application.Modules.ClaudeTest.Dtos;

namespace IAConector.Application.Modules.ClaudeTest;

public interface IClaudeTestAppService {
    Task<TestClaudeResponseDto> AskAsync(TestClaudeRequestDto request, CancellationToken cancellationToken = default);
}
