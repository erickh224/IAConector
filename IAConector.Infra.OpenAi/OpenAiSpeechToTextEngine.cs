using System.Net.Http.Headers;
using System.Text.Json;
using IAConector.Infra.OpenAi.Options;
using IAConector.Abstractions.Speech;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.OpenAi;

public sealed class OpenAiSpeechToTextEngine : ISpeechToTextEngine {

    private readonly HttpClient _httpClient;
    private readonly IOptionsMonitor<OpenAiSpeechOptions> _options;

    public OpenAiSpeechToTextEngine(HttpClient httpClient, IOptionsMonitor<OpenAiSpeechOptions> options) {
        _httpClient = httpClient;
        _options = options;
    }

    public bool IsEnabled => !string.IsNullOrWhiteSpace(_options.CurrentValue.ApiKey);

    public async Task<string?> TranscribeAsync(byte[] audioContent, string mimeType, string? fileName = null, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        if(string.IsNullOrWhiteSpace(options.ApiKey)) {
            throw new InvalidOperationException("OpenAiSpeech:ApiKey no está configurada.");
        }

        using var content = new MultipartFormDataContent();
        var audioPart = new ByteArrayContent(audioContent);
        audioPart.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
        content.Add(audioPart, "file", fileName ?? "audio.ogg");
        content.Add(new StringContent(options.Model), "model");

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{options.BaseUrl.TrimEnd('/')}/v1/audio/transcriptions") {
            Content = content
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.ApiKey);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if(!response.IsSuccessStatusCode) {
            throw new InvalidOperationException($"OpenAI transcription error ({(int)response.StatusCode}): {responseBody}");
        }

        using var document = JsonDocument.Parse(responseBody);
        return document.RootElement.TryGetProperty("text", out var textProp) ? textProp.GetString() : null;
    }
}
