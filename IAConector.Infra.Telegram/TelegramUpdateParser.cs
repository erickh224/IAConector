using System.Text.Json;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;

namespace IAConector.Infra.Telegram;

public static class TelegramUpdateParser {

    /// <summary>Mensajes de servicio del grupo (tema creado, cerrado, renombrado, miembros, fijados): no son pedidos para el asistente.</summary>
    private static readonly string[] ServiceMessageKeys = [
        "forum_topic_created", "forum_topic_edited", "forum_topic_closed", "forum_topic_reopened",
        "general_forum_topic_hidden", "general_forum_topic_unhidden",
        "new_chat_members", "left_chat_member", "new_chat_title", "new_chat_photo", "delete_chat_photo",
        "pinned_message", "group_chat_created", "supergroup_chat_created", "migrate_to_chat_id", "migrate_from_chat_id",
        "message_auto_delete_timer_changed", "video_chat_started", "video_chat_ended", "video_chat_scheduled"
    ];

    public const int MaxQuotedTextChars = 1000;

    public static IReadOnlyList<InboundChatMessage> ParseWebhookBody(string rawBody, TelegramOptions options, TelegramForumOptions? forumOptions = null) {
        if(string.IsNullOrWhiteSpace(rawBody)) {
            return [];
        }

        using var document = JsonDocument.Parse(rawBody);
        var message = TryParseUpdate(document.RootElement, options, forumOptions);
        return message == null ? [] : [message];
    }

    /// <summary>Null si el update no es un botón apretado (o le falta algún campo obligatorio).</summary>
    public static TelegramCallbackQuery? TryParseCallbackQuery(JsonElement update) {
        if(!update.TryGetProperty("callback_query", out var callback)) {
            return null;
        }

        var id = callback.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
        var data = callback.TryGetProperty("data", out var dataProp) ? dataProp.GetString() : null;
        if(string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(data)) {
            return null;
        }

        if(!callback.TryGetProperty("message", out var message)
            || !message.TryGetProperty("message_id", out var messageIdProp)
            || !messageIdProp.TryGetInt64(out var messageId)
            || !message.TryGetProperty("chat", out var chat)
            || !chat.TryGetProperty("id", out var chatIdProp)) {
            return null;
        }

        var chatId = chatIdProp.ValueKind == JsonValueKind.Number ? chatIdProp.GetInt64().ToString() : chatIdProp.GetString();
        if(string.IsNullOrWhiteSpace(chatId)) {
            return null;
        }

        string fromId = "unknown";
        if(callback.TryGetProperty("from", out var from) && from.TryGetProperty("id", out var fromIdProp)) {
            fromId = fromIdProp.ValueKind == JsonValueKind.Number ? fromIdProp.GetInt64().ToString() : fromIdProp.GetString() ?? "unknown";
        }

        return new TelegramCallbackQuery {
            Id = id,
            ChatId = chatId,
            ThreadId = ReadTopicThreadId(message),
            MessageId = messageId,
            FromId = fromId,
            Data = data
        };
    }

    public static InboundChatMessage? TryParseUpdate(JsonElement update, TelegramOptions options, TelegramForumOptions? forumOptions = null) {
        if(!update.TryGetProperty("message", out var messageElement)) {
            return null;
        }

        if(!messageElement.TryGetProperty("message_id", out var messageIdProp) || IsServiceMessage(messageElement)) {
            return null;
        }

        var messageId = messageIdProp.ValueKind == JsonValueKind.Number
            ? messageIdProp.GetInt64().ToString()
            : messageIdProp.GetString();
        if(string.IsNullOrWhiteSpace(messageId)) {
            return null;
        }

        if(!messageElement.TryGetProperty("chat", out var chat) || !chat.TryGetProperty("id", out var chatIdProp)) {
            return null;
        }

        var conversationId = chatIdProp.ValueKind == JsonValueKind.Number
            ? chatIdProp.GetInt64().ToString()
            : chatIdProp.GetString() ?? "unknown";

        var chatType = chat.TryGetProperty("type", out var typeProp) ? typeProp.GetString() ?? "private" : "private";
        var isPrivate = chatType.Equals("private", StringComparison.OrdinalIgnoreCase);
        var isForumChat = forumOptions?.IsForumChat(conversationId) == true;

        string senderId = "unknown";
        string? displayName = null;
        string? username = null;
        if(messageElement.TryGetProperty("from", out var from)) {
            if(from.TryGetProperty("id", out var fromIdProp)) {
                senderId = fromIdProp.ValueKind == JsonValueKind.Number
                    ? fromIdProp.GetInt64().ToString()
                    : fromIdProp.GetString() ?? "unknown";
            }

            var first = from.TryGetProperty("first_name", out var firstProp) ? firstProp.GetString() : null;
            var last = from.TryGetProperty("last_name", out var lastProp) ? lastProp.GetString() : null;
            username = from.TryGetProperty("username", out var userProp) ? userProp.GetString() : null;
            displayName = string.Join(' ', new[] { first, last }.Where(x => !string.IsNullOrWhiteSpace(x)));
            if(string.IsNullOrWhiteSpace(displayName)) {
                displayName = username;
            }
        }

        var receivedAt = messageElement.TryGetProperty("date", out var dateProp) && dateProp.TryGetInt64(out var unix)
            ? DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime
            : DateTime.UtcNow;

        string? text = null;
        if(messageElement.TryGetProperty("text", out var textProp)) {
            text = textProp.GetString();
        } else if(messageElement.TryGetProperty("caption", out var captionProp)) {
            text = captionProp.GetString();
        }

        var attachments = new List<ChatAttachment>();
        if(messageElement.TryGetProperty("photo", out var photos) && photos.ValueKind == JsonValueKind.Array) {
            JsonElement? best = null;
            var bestSize = -1L;
            foreach(var photo in photos.EnumerateArray()) {
                var size = photo.TryGetProperty("file_size", out var sizeProp) && sizeProp.TryGetInt64(out var s) ? s : 0;
                if(size >= bestSize && photo.TryGetProperty("file_id", out _)) {
                    best = photo;
                    bestSize = size;
                }
            }

            if(best is { } photoBest) {
                attachments.Add(CreateAttachment(photoBest, "image/jpeg", null));
            }
        } else if(messageElement.TryGetProperty("document", out var document)) {
            var mime = document.TryGetProperty("mime_type", out var mimeProp) ? mimeProp.GetString() ?? "application/octet-stream" : "application/octet-stream";
            var fileName = document.TryGetProperty("file_name", out var nameProp) ? nameProp.GetString() : null;
            attachments.Add(CreateAttachment(document, mime, fileName));
        } else if(messageElement.TryGetProperty("voice", out var voice)) {
            attachments.Add(CreateAttachment(voice, "audio/ogg", "voice.ogg"));
        } else if(messageElement.TryGetProperty("audio", out var audio)) {
            var mime = audio.TryGetProperty("mime_type", out var mimeProp) ? mimeProp.GetString() ?? "audio/mpeg" : "audio/mpeg";
            var fileName = audio.TryGetProperty("file_name", out var nameProp) ? nameProp.GetString() : null;
            attachments.Add(CreateAttachment(audio, mime, fileName));
        } else if(messageElement.TryGetProperty("video", out var video)) {
            var mime = video.TryGetProperty("mime_type", out var mimeProp) ? mimeProp.GetString() ?? "video/mp4" : "video/mp4";
            var fileName = video.TryGetProperty("file_name", out var nameProp) ? nameProp.GetString() : null;
            attachments.Add(CreateAttachment(video, mime, fileName));
        } else if(messageElement.TryGetProperty("video_note", out var videoNote)) {
            attachments.Add(CreateAttachment(videoNote, "video/mp4", "video_note.mp4"));
        }

        // El grupo de temas es del owner: todo lo que escribe ahí es para el bot, sin mencionarlo.
        var mentioned = isForumChat || IsBotMentioned(messageElement, text, options, isPrivate);

        var threadId = isForumChat ? ReadTopicThreadId(messageElement) : null;
        var (replyToMessageId, quotedText) = ReadReply(messageElement);

        return new InboundChatMessage {
            MessageId = messageId,
            Channel = ChatChannel.Telegram,
            ConversationId = new ChatAddress(conversationId, threadId).ToString(),
            ThreadId = threadId,
            Sender = new ChatUser { Id = senderId, DisplayName = displayName, Username = username },
            Text = text,
            Attachments = attachments,
            IsBotMentioned = mentioned,
            IsGroupConversation = !isPrivate,
            ReceivedAtUtc = receivedAt,
            ReplyToMessageId = replyToMessageId,
            QuotedText = quotedText,
            MediaGroupId = ReadString(messageElement, "media_group_id")
        };
    }

    /// <summary>
    /// La respuesta explícita y su texto: la parte citada si se eligió una, si no el texto o la leyenda del mensaje
    /// respondido. En un tema, Telegram pone como reply_to_message el mensaje que creó el tema aunque no se responda a
    /// nada; ese no cuenta.
    /// </summary>
    private static (string? MessageId, string? QuotedText) ReadReply(JsonElement messageElement) {
        if(!messageElement.TryGetProperty("reply_to_message", out var reply)
            || !reply.TryGetProperty("message_id", out var replyIdProp)
            || !replyIdProp.TryGetInt64(out var replyId)
            || IsTopicRoot(messageElement, reply, replyId)) {
            return (null, null);
        }

        var quoted = messageElement.TryGetProperty("quote", out var quote) ? ReadString(quote, "text") : null;
        if(string.IsNullOrWhiteSpace(quoted)) {
            quoted = ReadString(reply, "text") ?? ReadString(reply, "caption");
        }

        return (replyId.ToString(System.Globalization.CultureInfo.InvariantCulture), Trim(quoted));
    }

    private static bool IsTopicRoot(JsonElement messageElement, JsonElement reply, long replyId) {
        if(reply.TryGetProperty("forum_topic_created", out _)) {
            return true;
        }

        return ReadTopicThreadId(messageElement) == replyId;
    }

    private static string? ReadString(JsonElement element, string property) {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static string? Trim(string? text) {
        if(string.IsNullOrWhiteSpace(text)) {
            return null;
        }

        var trimmed = text.Trim();
        return trimmed.Length <= MaxQuotedTextChars ? trimmed : trimmed[..MaxQuotedTextChars].TrimEnd() + "…";
    }

    /// <summary>
    /// El tema del mensaje, solo si es un mensaje de tema de foro. Las respuestas en grupos comunes también
    /// traen message_thread_id (el hilo de respuestas) y no son un tema; el tema General no trae ninguno.
    /// </summary>
    private static long? ReadTopicThreadId(JsonElement messageElement) {
        var isTopicMessage = messageElement.TryGetProperty("is_topic_message", out var topicProp) && topicProp.ValueKind == JsonValueKind.True;
        return isTopicMessage
            && messageElement.TryGetProperty("message_thread_id", out var threadProp)
            && threadProp.TryGetInt64(out var threadId)
            ? threadId
            : null;
    }

    private static bool IsServiceMessage(JsonElement messageElement) {
        return ServiceMessageKeys.Any(key => messageElement.TryGetProperty(key, out _));
    }

    private static bool IsBotMentioned(JsonElement messageElement, string? text, TelegramOptions options, bool isPrivate) {
        if(isPrivate && options.ProcessAllPrivateChats) {
            return true;
        }

        if(!string.IsNullOrWhiteSpace(options.BotUsername) && !string.IsNullOrWhiteSpace(text)) {
            if(text.Contains($"@{options.BotUsername}", StringComparison.OrdinalIgnoreCase)) {
                return true;
            }
        }

        if(messageElement.TryGetProperty("entities", out var entities) && entities.ValueKind == JsonValueKind.Array) {
            foreach(var entity in entities.EnumerateArray()) {
                var type = entity.TryGetProperty("type", out var typeProp) ? typeProp.GetString() : null;
                if(type is "mention" or "text_mention" or "bot_command") {
                    return true;
                }
            }
        }

        if(messageElement.TryGetProperty("caption_entities", out var captionEntities) && captionEntities.ValueKind == JsonValueKind.Array) {
            foreach(var entity in captionEntities.EnumerateArray()) {
                var type = entity.TryGetProperty("type", out var typeProp) ? typeProp.GetString() : null;
                if(type is "mention" or "text_mention" or "bot_command") {
                    return true;
                }
            }
        }

        return !options.RequireTriggerInGroups;
    }

    private static ChatAttachment CreateAttachment(JsonElement media, string mimeType, string? fileName) {
        var fileId = media.TryGetProperty("file_id", out var idProp) ? idProp.GetString() ?? string.Empty : string.Empty;
        long? size = media.TryGetProperty("file_size", out var sizeProp) && sizeProp.TryGetInt64(out var s) ? s : null;
        return new ChatAttachment {
            ExternalMediaId = fileId,
            MimeType = mimeType,
            FileName = fileName,
            SizeBytes = size
        };
    }
}
