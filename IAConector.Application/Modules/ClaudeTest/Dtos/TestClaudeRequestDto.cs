namespace IAConector.Application.Modules.ClaudeTest.Dtos;

public sealed class TestClaudeRequestDto {
    public string Prompt { get; set; } = null!;
    public string? SystemPrompt { get; set; }
    public int? MaxTokens { get; set; }
}
