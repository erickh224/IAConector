namespace IAConector.Application.Modules.ChatCommands;

public static class ForumTopicUrl {
    public static string For(string forumChatId, long threadId) {
        var chat = forumChatId.StartsWith("-100", StringComparison.Ordinal) ? forumChatId[4..] : forumChatId.TrimStart('-');
        return $"https://t.me/c/{chat}/{threadId}";
    }
}
