using System.Text.Json;
using IAConector.Infra.GoogleChat.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.GoogleChat;

public sealed class GoogleChatInboundAdapter : IChatInboundAdapter {

    private readonly GoogleChatOptions _options;
    private readonly IGoogleChatRequestVerifier _verifier;

    public GoogleChatInboundAdapter(IOptions<GoogleChatOptions> options, IGoogleChatRequestVerifier verifier) {
        _options = options.Value;
        _verifier = verifier;
    }

    public ChatChannel Channel => ChatChannel.GoogleChat;

    public async Task<InboundWebhookResult> ParseWebhookAsync(InboundWebhookRequest request, CancellationToken cancellationToken = default) {
        if(!_options.Enabled) {
            return new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "Google Chat connector is disabled."
            };
        }

        request.Headers.TryGetValue("Authorization", out var authorization);
        if(!await _verifier.IsFromGoogleChatAsync(authorization, cancellationToken)) {
            return new InboundWebhookResult {
                IsValid = false,
                ErrorMessage = "Invalid Google Chat request token."
            };
        }

        return Parse(request.RawBody);
    }

    private static InboundWebhookResult Parse(string rawBody) {
        if(string.IsNullOrWhiteSpace(rawBody)) {
            return new InboundWebhookResult();
        }

        using var document = JsonDocument.Parse(rawBody);
        var root = document.RootElement;

        var eventType = root.TryGetProperty("type", out var typeProp) ? typeProp.GetString() : null;
        if(!string.Equals(eventType, "MESSAGE", StringComparison.OrdinalIgnoreCase)) {
            return new InboundWebhookResult();
        }

        if(!root.TryGetProperty("message", out var message)) {
            return new InboundWebhookResult();
        }

        var spaceName = root.TryGetProperty("space", out var space) && space.TryGetProperty("name", out var spaceNameProp)
            ? spaceNameProp.GetString() ?? "unknown"
            : "unknown";

        var messageName = message.TryGetProperty("name", out var nameProp) ? nameProp.GetString() ?? Guid.NewGuid().ToString() : Guid.NewGuid().ToString();
        var text = message.TryGetProperty("text", out var textProp) ? textProp.GetString() : null;
        var senderName = message.TryGetProperty("sender", out var sender) && sender.TryGetProperty("name", out var senderNameProp)
            ? senderNameProp.GetString() ?? "unknown"
            : "unknown";
        var senderDisplay = message.TryGetProperty("sender", out var sender2) && sender2.TryGetProperty("displayName", out var displayProp)
            ? displayProp.GetString()
            : null;

        var isBotMentioned = false;
        if(message.TryGetProperty("annotations", out var annotations)) {
            foreach(var annotation in annotations.EnumerateArray()) {
                if(annotation.TryGetProperty("type", out var annotationType)
                   && annotationType.GetString() == "USER_MENTION"
                   && annotation.TryGetProperty("userMention", out var userMention)
                   && userMention.TryGetProperty("user", out var user)
                   && user.TryGetProperty("type", out var userType)
                   && userType.GetString() == "BOT") {
                    isBotMentioned = true;
                    break;
                }
            }
        }

        var attachments = new List<ChatAttachment>();
        if(message.TryGetProperty("attachment", out var attachmentArray)) {
            foreach(var attachment in attachmentArray.EnumerateArray()) {
                var attachmentName = attachment.TryGetProperty("name", out var attName) ? attName.GetString() ?? string.Empty : string.Empty;
                var contentName = attachment.TryGetProperty("contentName", out var contentNameProp) ? contentNameProp.GetString() : null;
                var contentType = attachment.TryGetProperty("contentType", out var contentTypeProp) ? contentTypeProp.GetString() ?? "application/octet-stream" : "application/octet-stream";
                string? downloadUrl = null;

                if(attachment.TryGetProperty("attachmentDataRef", out var dataRef) && dataRef.TryGetProperty("resourceName", out var resourceName)) {
                    downloadUrl = resourceName.GetString();
                }

                attachments.Add(new ChatAttachment {
                    ExternalMediaId = attachmentName,
                    FileName = contentName,
                    MimeType = contentType,
                    DownloadUrl = downloadUrl
                });
            }
        }

        var inbound = new InboundChatMessage {
            MessageId = messageName,
            Channel = ChatChannel.GoogleChat,
            ConversationId = spaceName,
            Sender = new ChatUser { Id = senderName, DisplayName = senderDisplay },
            Text = text,
            Attachments = attachments,
            IsBotMentioned = isBotMentioned,
            ReceivedAtUtc = DateTime.UtcNow
        };

        return new InboundWebhookResult {
            Messages = [inbound]
        };
    }
}
