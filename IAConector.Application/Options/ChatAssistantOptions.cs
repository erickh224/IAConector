namespace IAConector.Application.Options;

public sealed class ChatAssistantOptions {
    public const string SectionName = "ChatAssistant";

    public string[] TriggerKeywords { get; set; } = ["@ia", "@asistente", "@bot"];
    public long MaxAttachmentSizeBytes { get; set; } = 10 * 1024 * 1024;
    public int MaxExtractedTextChars { get; set; } = 100_000;
    public int MaxResponseChars { get; set; } = 4000;

    /// <summary>Turnos anteriores que se reenvían en cada request. Más historial = más contexto y más tokens.</summary>
    public int HistoryMaxMessages { get; set; } = 20;

    /// <summary>Minutos de inactividad tras los cuales la sesión se cierra sola. 0 = nunca.</summary>
    public int SessionIdleTimeoutMinutes { get; set; } = 120;

    /// <summary>Tope de salida por turno. Acota thinking + texto en los modelos con thinking activo.</summary>
    public int MaxTokens { get; set; } = 8192;

    /// <summary>Esfuerzo del modelo: <c>low</c> | <c>medium</c> | <c>high</c> | <c>xhigh</c> | <c>max</c>. Vacío = default del modelo.</summary>
    public string? Effort { get; set; }

    /// <summary>Modelo para el chat. Vacío = el de <c>Anthropic:Model</c>.</summary>
    public string? Model { get; set; }
    public string SystemPrompt { get; set; } =
        "Eres un asistente de IA integrado en un chat corporativo. " +
        "Responde en español de forma clara y concisa. " +
        "Si el usuario adjunta un documento o imagen, basa tu respuesta en su contenido. " +
        "Si no puedes leer el archivo o falta información, indícalo explícitamente. " +
        "No inventes datos que no estén en el mensaje o el adjunto.";
}
