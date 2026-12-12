namespace IAConector.Application.Options;

public sealed class ChatAssistantOptions {
    public const string SectionName = "ChatAssistant";

    public string[] TriggerKeywords { get; set; } = ["@ia", "@asistente", "@bot"];
    public long MaxAttachmentSizeBytes { get; set; } = 10 * 1024 * 1024;
    public int MaxExtractedTextChars { get; set; } = 100_000;
    public int MaxResponseChars { get; set; } = 4000;

    public int HistoryMaxMessages { get; set; } = 20;

    public int SessionIdleTimeoutMinutes { get; set; } = 120;

    public int MaxTokens { get; set; } = 8192;

    public string? Effort { get; set; }

    public string? Model { get; set; }
    public string SystemPrompt { get; set; } =
        "Eres un asistente de IA integrado en un chat corporativo. " +
        "Responde en español de forma clara y concisa. " +
        "Si el usuario adjunta un documento o imagen, basa tu respuesta en su contenido. " +
        "Si no puedes leer el archivo o falta información, indícalo explícitamente. " +
        "No inventes datos que no estén en el mensaje o el adjunto.";
}
