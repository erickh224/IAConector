namespace IAConector.Application.Modules.ClaudeTest.Dtos;

public sealed class TestClaudeResponseDto {
    public string Text { get; set; } = null!;
    public string Model { get; set; } = null!;
    public int TokensInput { get; set; }
    public int TokensOutput { get; set; }
}
