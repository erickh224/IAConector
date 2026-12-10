using IAConector.Infra.GoogleChat.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.GoogleChat;

public sealed class GoogleChatMediaDownloader : IChatMediaDownloader {

    private readonly HttpClient _httpClient;
    private readonly GoogleChatOptions _options;
    private readonly GoogleChatTokenProvider _tokenProvider;

    public GoogleChatMediaDownloader(HttpClient httpClient, IOptions<GoogleChatOptions> options, GoogleChatTokenProvider tokenProvider) {
        _httpClient = httpClient;
        _options = options.Value;
        _tokenProvider = tokenProvider;
    }

    public ChatChannel Channel => ChatChannel.GoogleChat;

    public async Task<DownloadedMedia> DownloadAsync(ChatAttachment attachment, CancellationToken cancellationToken = default) {
        if(string.IsNullOrWhiteSpace(attachment.DownloadUrl)) {
            throw new InvalidOperationException("Google Chat attachment does not include a download reference.");
        }

        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        if(string.IsNullOrWhiteSpace(token)) {
            throw new InvalidOperationException("Google Chat service account is required to download attachments.");
        }

        var url = $"https://chat.googleapis.com/v1/media/{attachment.DownloadUrl}?alt=media";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if(!response.IsSuccessStatusCode) {
            throw new InvalidOperationException($"Google Chat attachment download failed ({(int)response.StatusCode}).");
        }

        return new DownloadedMedia {
            Content = bytes,
            MimeType = attachment.MimeType,
            FileName = attachment.FileName,
            SizeBytes = bytes.LongLength
        };
    }
}
