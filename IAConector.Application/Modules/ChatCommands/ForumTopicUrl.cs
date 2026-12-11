namespace IAConector.Application.Modules.ChatCommands;

public static class ForumTopicUrl {
    /// <summary>Enlace a un tema de un supergrupo: t.me/c/&lt;id del chat sin el -100&gt;/&lt;tema&gt;.</summary>
    public static string For(string forumChatId, long threadId) {
        var chat = forumChatId.StartsWith("-100", StringComparison.Ordinal) ? forumChatId[4..] : forumChatId.TrimStart('-');
        return $"https://t.me/c/{chat}/{threadId}";
    }
}
