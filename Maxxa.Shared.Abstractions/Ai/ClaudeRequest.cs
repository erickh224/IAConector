namespace Maxxa.Shared.Abstractions.Ai;

public sealed class ClaudeRequest {
    public string? SystemPrompt { get; init; }

    /// <summary>Historial completo de la conversación, en orden. El primero debe ser <c>user</c>.</summary>
    public IReadOnlyList<ClaudeMessage> Messages { get; init; } = [];

    /// <summary>
    /// Tope de salida. Ojo: en los modelos con thinking activado por defecto acota
    /// <b>thinking + texto</b>, no sólo la respuesta visible.
    /// </summary>
    public int MaxTokens { get; init; } = 8192;

    /// <summary>Nivel de esfuerzo: <c>low</c> | <c>medium</c> | <c>high</c> | <c>xhigh</c> | <c>max</c>. Null = default del modelo.</summary>
    public string? Effort { get; init; }

    /// <summary>Modelo para esta llamada. Null = el configurado en <c>Anthropic:Model</c>.</summary>
    public string? Model { get; init; }

    /// <summary>
    /// Servidores MCP remotos habilitados para este turno. Anthropic los resuelve del lado de
    /// ellos — no compiten por rondas con las tools que ejecuta <c>CompleteWithToolsAsync</c>.
    /// </summary>
    public IReadOnlyList<ClaudeMcpServer> McpServers { get; init; } = [];

    /// <summary>
    /// Marca un breakpoint de caché al final del system prompt. Como el orden de render es
    /// <c>tools</c> → <c>system</c> → <c>messages</c>, cachea también el catálogo de herramientas.
    /// </summary>
    public bool CacheSystemPrompt { get; init; } = true;

    public static ClaudeRequest FromPrompt(string systemPrompt, string userText, int maxTokens = 8192) {
        return new ClaudeRequest {
            SystemPrompt = systemPrompt,
            MaxTokens = maxTokens,
            Messages = [ClaudeMessage.FromText(ClaudeRoles.User, userText)]
        };
    }
}
