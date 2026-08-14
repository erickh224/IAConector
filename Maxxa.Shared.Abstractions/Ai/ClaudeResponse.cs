namespace Maxxa.Shared.Abstractions.Ai;

public static class ClaudeStopReason {
    public const string EndTurn = "end_turn";
    public const string MaxTokens = "max_tokens";
    public const string ToolUse = "tool_use";
    public const string PauseTurn = "pause_turn";
    public const string Refusal = "refusal";

    /// <summary>No viene de la API: lo marca el cliente cuando se agotaron las rondas de herramientas.</summary>
    public const string ToolRoundsExhausted = "tool_rounds_exhausted";
}

public sealed class ClaudeResponse {
    public string Text { get; init; } = null!;

    /// <summary>Bloques crudos de la respuesta, para persistir y reenviar el turno sin modificar.</summary>
    public string? RawContentJson { get; init; }

    public string? StopReason { get; init; }

    /// <summary>Categoría del rechazo cuando <see cref="StopReason"/> es <c>refusal</c>.</summary>
    public string? RefusalCategory { get; init; }

    public int InputTokens { get; init; }
    public int OutputTokens { get; init; }
    public int CacheReadInputTokens { get; init; }
    public int CacheCreationInputTokens { get; init; }
    public string Model { get; init; } = null!;

    public bool IsRefusal => string.Equals(StopReason, ClaudeStopReason.Refusal, StringComparison.Ordinal);
    public bool IsTruncated => string.Equals(StopReason, ClaudeStopReason.MaxTokens, StringComparison.Ordinal);
    public bool ToolRoundsExhausted => string.Equals(StopReason, ClaudeStopReason.ToolRoundsExhausted, StringComparison.Ordinal);
}
