using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IAConector.Infra.WhatsApp.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.WhatsApp;

public sealed class WhatsAppInboundAdapter : IChatInboundAdapter {

    private readonly WhatsAppOptions _options;

    public WhatsAppInboundAdapter(IOptions<WhatsAppOptions> options) {
        _options = options.Value;
    }

    public ChatChannel Channel => ChatChannel.WhatsApp;

    public Task<InboundWebhookResult> ParseWebhookAsync(InboundWebhookRequest request, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return Task.FromResult(new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "WhatsApp connector is disabled."
            });
        }

        if(request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)) {
            request.QueryParameters.TryGetValue("hub.mode", out var mode);
            request.QueryParameters.TryGetValue("hub.verify_token", out var token);
            request.QueryParameters.TryGetValue("hub.challenge", out var challenge);

            if(mode == "subscribe" && IsVerifyToken(token) && !string.IsNullOrWhiteSpace(challenge)) {
                return Task.FromResult(new InboundWebhookResult {
                    IsVerificationChallenge = true,
                    VerificationChallenge = challenge
                });
            }

            return Task.FromResult(new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "Invalid WhatsApp verification request."
            });
        }

        if(!WhatsAppSignatureValidator.IsValid(request.RawBody, request.Headers, _options)) {
            return Task.FromResult(new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "Invalid WhatsApp webhook signature."
            });
        }

        var messages = ParseMessages(request.RawBody);
        return Task.FromResult(new InboundWebhookResult {
            Messages = messages
        });
    }

    private bool IsVerifyToken(string? received) {
        return !string.IsNullOrWhiteSpace(_options.VerifyToken) && received != null
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(received), Encoding.UTF8.GetBytes(_options.VerifyToken));
    }

    private static List<InboundChatMessage> ParseMessages(string rawBody) {
        var result = new List<InboundChatMessage>();

        using var document = JsonDocument.Parse(rawBody);
        if(!document.RootElement.TryGetProperty("entry", out var entries)) {
            return result;
        }

        foreach(var entry in entries.EnumerateArray()) {
            if(!entry.TryGetProperty("changes", out var changes)) {
                continue;
            }

            foreach(var change in changes.EnumerateArray()) {
                if(!change.TryGetProperty("value", out var value)) {
                    continue;
                }

                if(!value.TryGetProperty("messages", out var messages)) {
                    continue;
                }

                var conversationId = value.TryGetProperty("metadata", out var metadata) && metadata.TryGetProperty("phone_number_id", out var phoneNumberId)
                    ? phoneNumberId.GetString() ?? "unknown"
                    : "unknown";

                foreach(var message in messages.EnumerateArray()) {
                    var parsed = ParseSingleMessage(message, conversationId, value);
                    if(parsed != null) {
                        result.Add(parsed);
                    }
                }
            }
        }

        return result;
    }

    private static InboundChatMessage? ParseSingleMessage(JsonElement message, string defaultConversationId, JsonElement value) {
        var messageId = message.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
        if(string.IsNullOrWhiteSpace(messageId)) {
            return null;
        }

        var from = message.TryGetProperty("from", out var fromProp) ? fromProp.GetString() ?? "unknown" : "unknown";
        var timestamp = message.TryGetProperty("timestamp", out var tsProp) && long.TryParse(tsProp.GetString(), out var unix)
            ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
            : DateTime.UtcNow;

        string? text = null;
        var attachments = new List<ChatAttachment>();

        if(message.TryGetProperty("text", out var textObj) && textObj.TryGetProperty("body", out var bodyProp)) {
            text = bodyProp.GetString();
        }

        if(message.TryGetProperty("image", out var image)) {
            attachments.Add(ParseMediaAttachment(image, "image/jpeg"));
        } else if(message.TryGetProperty("document", out var doc)) {
            var mime = doc.TryGetProperty("mime_type", out var mimeProp) ? mimeProp.GetString() ?? "application/octet-stream" : "application/octet-stream";
            attachments.Add(ParseMediaAttachment(doc, mime));
        }

        var groupId = message.TryGetProperty("group_id", out var groupProp) ? groupProp.GetString() : null;
        var conversationId = !string.IsNullOrWhiteSpace(groupId) ? groupId! : from;

        return new InboundChatMessage {
            MessageId = messageId!,
            Channel = ChatChannel.WhatsApp,
            ConversationId = conversationId,
            Sender = new ChatUser { Id = from },
            Text = text,
            Attachments = attachments,
            IsBotMentioned = false,
            ReceivedAtUtc = timestamp
        };
    }

    private static ChatAttachment ParseMediaAttachment(JsonElement media, string defaultMime) {
        var mediaId = media.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? string.Empty : string.Empty;
        var mime = media.TryGetProperty("mime_type", out var mimeProp) ? mimeProp.GetString() ?? defaultMime : defaultMime;
        var fileName = media.TryGetProperty("filename", out var fileProp) ? fileProp.GetString() : null;
        long? size = media.TryGetProperty("file_size", out var sizeProp) && sizeProp.TryGetInt64(out var s) ? s : null;

        return new ChatAttachment {
            ExternalMediaId = mediaId,
            MimeType = mime,
            FileName = fileName,
            SizeBytes = size
        };
    }
}
