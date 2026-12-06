namespace Maxxa.Shared.Abstractions.Speech;

public interface ISpeechToTextEngine {

    /// <summary>
    /// Falso cuando no hay credenciales configuradas — permite al llamador degradar
    /// silenciosamente en vez de intentar una llamada que va a fallar siempre.
    /// </summary>
    bool IsEnabled { get; }

    Task<string?> TranscribeAsync(byte[] audioContent, string mimeType, string? fileName = null, CancellationToken cancellationToken = default);
}
