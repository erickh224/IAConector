using System.Text.Json;
using IAConector.Abstractions.Pairing;

namespace IAConector.Infra.Telegram;

public static class TelegramPairingUpdateReader {

    private const string _startCommand = "/start";

    public static TelegramPairingSignal? TryRead(JsonElement update, string? botUsername) {
        if(update.ValueKind != JsonValueKind.Object) {
            return null;
        }

        if(update.TryGetProperty("my_chat_member", out var membership)) {
            return ReadMembership(membership);
        }

        if(!update.TryGetProperty("message", out var message) || !TryReadChat(message, out var chatId, out var chatType, out var title)) {
            return null;
        }

        if(message.TryGetProperty("migrate_to_chat_id", out var migrated) && migrated.TryGetInt64(out var newChatId)) {
            return new TelegramChatMigrated(chatId, newChatId);
        }

        if(!message.TryGetProperty("text", out var textElement) || textElement.ValueKind != JsonValueKind.String
            || ReadStartPayload(textElement.GetString(), botUsername) is not { } payload
            || !message.TryGetProperty("from", out var from) || !from.TryGetProperty("id", out var userIdElement) || !userIdElement.TryGetInt64(out var userId)) {
            return null;
        }

        return new TelegramStartCommand(chatId, chatType, title, userId, Text(from, "first_name"), Text(from, "last_name"), Text(from, "username"), payload);
    }

    public static string? ReadStartPayload(string? text, string? botUsername) {
        if(text == null || !text.StartsWith(_startCommand, StringComparison.Ordinal)) {
            return null;
        }

        var rest = text[_startCommand.Length..];
        if(rest.StartsWith('@')) {
            var end = rest.IndexOf(' ');
            var mention = end < 0 ? rest[1..] : rest[1..end];
            if(!string.IsNullOrWhiteSpace(botUsername) && !string.Equals(mention, botUsername.TrimStart('@'), StringComparison.OrdinalIgnoreCase)) {
                return null;
            }

            rest = end < 0 ? string.Empty : rest[end..];
        }

        if(rest.Length == 0 || rest[0] != ' ') {
            return null;
        }

        var payload = rest.Trim();
        return payload.Length > 0 && !payload.Contains(' ') ? payload : null;
    }

    private static TelegramBotMembershipChanged? ReadMembership(JsonElement membership) {
        if(!TryReadChat(membership, out var chatId, out var chatType, out var title)
            || !membership.TryGetProperty("new_chat_member", out var member) || Text(member, "status") is not { } status) {
            return null;
        }

        return new TelegramBotMembershipChanged(chatId, chatType, title, status);
    }

    private static bool TryReadChat(JsonElement container, out long chatId, out string chatType, out string? title) {
        chatId = 0;
        chatType = string.Empty;
        title = null;
        if(!container.TryGetProperty("chat", out var chat) || !chat.TryGetProperty("id", out var id) || !id.TryGetInt64(out chatId)) {
            return false;
        }

        chatType = Text(chat, "type") ?? string.Empty;
        title = Text(chat, "title");
        return true;
    }

    private static string? Text(JsonElement element, string property) {
        return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
