using System.Text;
using System.Text.Json;
using IAConector.Infra.GoogleChat.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.GoogleChat;

public sealed class GoogleChatOutboundClient : IChatOutboundClient {

    private readonly HttpClient _httpClient;
    private readonly GoogleChatOptions _options;
    private readonly GoogleChatTokenProvider _tokenProvider;

    public GoogleChatOutboundClient(HttpClient httpClient, IOptions<GoogleChatOptions> options, GoogleChatTokenProvider tokenProvider) {
        _httpClient = httpClient;
        _options = options.Value;
        _tokenProvider = tokenProvider;
    }

    public ChatChannel Channel => ChatChannel.GoogleChat;

    public async Task SendTextAsync(OutboundChatMessage message, CancellationToken cancellationToken = default) {
        if(!_options.Enabled || _options.UseSynchronousReplies) {
            return;
        }

        var token = await _tokenProvider.GetAccessTokenAsync(cancellationToken);
        if(string.IsNullOrWhiteSpace(token)) {
            throw new InvalidOperationException("Google Chat service account is not configured for async replies.");
        }

        var url = $"https://chat.googleapis.com/v1/{message.ConversationId}/messages";
        var payload = new { text = message.Text };

        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if(!response.IsSuccessStatusCode) {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"Google Chat send message failed ({(int)response.StatusCode}): {body}");
        }
    }

    public Task SendDocumentAsync(OutboundChatDocument document, CancellationToken cancellationToken = default) {
        throw new NotSupportedException("El envío de documentos por Google Chat aún no está implementado.");
    }
}
