using System.Text.Json;
using System.Text.RegularExpressions;

namespace IAConector.Infra.Telegram.Setup;

public sealed record TelegramSetupChat(long ChatId, string? Title);

/// <summary>
/// Lo que el setup sacó de los mensajes recientes del bot. <see cref="OwnerUserId"/> es quien escribió en el grupo con
/// temas o, si no hay grupo, en el chat privado. <see cref="GroupWithoutTopics"/>: hubo un mensaje en un grupo que todavía
/// no tiene los temas activados. <see cref="NextOffset"/> confirma lo leído en el siguiente getUpdates.
/// </summary>
public sealed record TelegramSetupDetection(
    long? OwnerUserId,
    string? OwnerName,
    TelegramSetupChat? ForumGroup,
    TelegramSetupChat? GroupWithoutTopics,
    bool PrivateMessageSeen,
    long NextOffset);

/// <summary>
/// Detecta el id del dueño y el del grupo con temas a partir de la respuesta de getUpdates, como hace el setup: la
/// persona escribe en el grupo (o al bot) y de ese mensaje salen los dos ids. Gana el mensaje más reciente; los de bots
/// y los de administradores anónimos no cuentan como dueño.
/// </summary>
public static partial class TelegramSetupDetector {

    public static bool LooksLikeBotToken(string? token) {
        return !string.IsNullOrWhiteSpace(token) && BotToken().IsMatch(token.Trim());
    }

    /// <summary><paramref name="updates"/> es el arreglo <c>result</c> de getUpdates.</summary>
    public static TelegramSetupDetection Detect(JsonElement updates, long currentOffset = 0) {
        return Detect(updates.ValueKind == JsonValueKind.Array ? updates.EnumerateArray().ToList() : [], currentOffset);
    }

    /// <summary>Los updates de varias llamadas a getUpdates, en el orden en que llegaron.</summary>
    public static TelegramSetupDetection Detect(IEnumerable<JsonElement> updates, long currentOffset = 0) {
        var nextOffset = currentOffset;
        TelegramSetupChat? forum = null;
        TelegramSetupChat? plainGroup = null;
        Person? forumSender = null;
        Person? privateSender = null;
        var privateMessageSeen = false;
        foreach(var update in updates) {
            if(TryGetInt64(update, "update_id", out var updateId)) {
                nextOffset = Math.Max(nextOffset, updateId + 1);
            }

            if(FirstObject(update, "message", "edited_message", "my_chat_member") is not { } message
                || !message.TryGetProperty("chat", out var chat)
                || !TryGetInt64(chat, "id", out var chatId)) {
                continue;
            }

            var sender = Sender(message);
            switch(String(chat, "type")) {
                case "private":
                    privateMessageSeen = true;
                    privateSender = sender ?? privateSender;
                    break;
                case "supergroup" when chat.TryGetProperty("is_forum", out var isForum) && isForum.ValueKind == JsonValueKind.True:
                    forum = new TelegramSetupChat(chatId, String(chat, "title"));
                    forumSender = sender ?? forumSender;
                    break;
                case "group" or "supergroup":
                    plainGroup = new TelegramSetupChat(chatId, String(chat, "title"));
                    break;
            }
        }

        var owner = forum != null ? forumSender ?? privateSender : privateSender;
        return new TelegramSetupDetection(owner?.Id, owner?.Name, forum, forum == null ? plainGroup : null, privateMessageSeen, nextOffset);
    }

    private static JsonElement? FirstObject(JsonElement update, params string[] names) {
        foreach(var name in names) {
            if(update.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object) {
                return value;
            }
        }

        return null;
    }

    private static Person? Sender(JsonElement message) {
        if(message.TryGetProperty("sender_chat", out _)
            || !message.TryGetProperty("from", out var from)
            || !TryGetInt64(from, "id", out var id)
            || (from.TryGetProperty("is_bot", out var isBot) && isBot.ValueKind == JsonValueKind.True)) {
            return null;
        }

        var name = string.Join(' ', new[] { String(from, "first_name"), String(from, "last_name") }.Where(part => !string.IsNullOrWhiteSpace(part)));
        if(name.Length == 0) {
            name = String(from, "username") ?? string.Empty;
        }

        return new Person(id, name.Length == 0 ? null : name);
    }

    private static bool TryGetInt64(JsonElement element, string name, out long value) {
        value = 0;
        return element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.Number && property.TryGetInt64(out value);
    }

    private static string? String(JsonElement element, string name) {
        return element.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String ? property.GetString() : null;
    }

    [GeneratedRegex(@"^\d{5,}:[A-Za-z0-9_-]{30,}$")]
    private static partial Regex BotToken();

    private sealed record Person(long Id, string? Name);
}
