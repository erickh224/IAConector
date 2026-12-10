using System.Text.Json;
using IAConector.Infra.WhatsApp.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.WhatsApp;

public sealed class WhatsAppMediaDownloader : IChatMediaDownloader {

    private readonly HttpClient _httpClient;
    private readonly WhatsAppOptions _options;

    public WhatsAppMediaDownloader(HttpClient httpClient, IOptions<WhatsAppOptions> options) {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public ChatChannel Channel => ChatChannel.WhatsApp;

    public async Task<DownloadedMedia> DownloadAsync(ChatAttachment attachment, CancellationToken cancellationToken = default) {
        if(string.IsNullOrWhiteSpace(_options.AccessToken)) {
            throw new InvalidOperationException("WhatsApp AccessToken is not configured.");
        }

        var mediaUrl = $"https://graph.facebook.com/{_options.GraphApiVersion}/{attachment.ExternalMediaId}";
        using var mediaRequest = new HttpRequestMessage(HttpMethod.Get, mediaUrl);
        mediaRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.AccessToken);

        using var mediaResponse = await _httpClient.SendAsync(mediaRequest, cancellationToken);
        var mediaBody = await mediaResponse.Content.ReadAsStringAsync(cancellationToken);
        if(!mediaResponse.IsSuccessStatusCode) {
            throw new InvalidOperationException($"WhatsApp media metadata failed ({(int)mediaResponse.StatusCode}): {mediaBody}");
        }

        using var document = JsonDocument.Parse(mediaBody);
        var downloadUrl = document.RootElement.TryGetProperty("url", out var urlProp) ? urlProp.GetString() : null;
        if(string.IsNullOrWhiteSpace(downloadUrl)) {
            throw new InvalidOperationException("WhatsApp media URL was not found.");
        }

        using var downloadRequest = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
        downloadRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.AccessToken);

        using var downloadResponse = await _httpClient.SendAsync(downloadRequest, cancellationToken);
        var bytes = await downloadResponse.Content.ReadAsByteArrayAsync(cancellationToken);
        if(!downloadResponse.IsSuccessStatusCode) {
            throw new InvalidOperationException($"WhatsApp media download failed ({(int)downloadResponse.StatusCode}).");
        }

        return new DownloadedMedia {
            Content = bytes,
            MimeType = attachment.MimeType,
            FileName = attachment.FileName,
            SizeBytes = bytes.LongLength
        };
    }
}
