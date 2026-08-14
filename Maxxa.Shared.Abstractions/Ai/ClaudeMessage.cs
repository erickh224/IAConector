namespace Maxxa.Shared.Abstractions.Ai;

public static class ClaudeRoles {
    public const string User = "user";
    public const string Assistant = "assistant";
}

/// <summary>Un turno de la conversación. La API es stateless: el historial completo viaja en cada request.</summary>
public sealed class ClaudeMessage {
    public string Role { get; init; } = ClaudeRoles.User;

    /// <summary>Contenido a construir (texto, imágenes, PDFs). Se ignora si <see cref="RawContentJson"/> tiene valor.</summary>
    public IReadOnlyList<ClaudeContentPart> Content { get; init; } = [];

    /// <summary>
    /// Bloques crudos tal cual los devolvió la API, para reenviar un turno del asistente **sin modificar**.
    /// Los bloques <c>thinking</c> vuelven con firma: editarlos o reconstruirlos hace que la API rechace el turno.
    /// </summary>
    public string? RawContentJson { get; init; }

    public static ClaudeMessage FromText(string role, string text) {
        return new ClaudeMessage {
            Role = role,
            Content = [new ClaudeContentPart { Text = text }]
        };
    }

    public static ClaudeMessage FromRaw(string role, string rawContentJson) {
        return new ClaudeMessage {
            Role = role,
            RawContentJson = rawContentJson
        };
    }
}
