using System.Text;
using System.Text.Json;
using IAConector.Infra.WhatsApp.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.WhatsApp;

public sealed class WhatsAppOutboundClient : IChatOutboundClient {

    private readonly HttpClient _httpClient;
    private readonly WhatsAppOptions _options;

    public WhatsAppOutboundClient(HttpClient httpClient, IOptions<WhatsAppOptions> options) {
        _httpClient = httpClient;
        _options = options.Value;
    }

    public ChatChannel Channel => ChatChannel.WhatsApp;

    public async Task SendTextAsync(OutboundChatMessage message, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return;
        }

        if(string.IsNullOrWhiteSpace(_options.AccessToken) || string.IsNullOrWhiteSpace(_options.PhoneNumberId)) {
            throw new InvalidOperationException("WhatsApp AccessToken and PhoneNumberId must be configured.");
        }

        var payload = new {
            messaging_product = "whatsapp",
            to = message.ConversationId,
            type = "text",
            text = new { body = message.Text }
        };

        var url = $"https://graph.facebook.com/{_options.GraphApiVersion}/{_options.PhoneNumberId}/messages";
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.AccessToken);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        if(!response.IsSuccessStatusCode) {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"WhatsApp send message failed ({(int)response.StatusCode}): {body}");
        }
    }

    public Task SendDocumentAsync(OutboundChatDocument document, CancellationToken cancellationToken = default) {
        throw new NotSupportedException("El envío de documentos por WhatsApp aún no está implementado.");
    }
}
