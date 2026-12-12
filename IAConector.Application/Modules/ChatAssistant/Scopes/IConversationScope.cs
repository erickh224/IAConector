namespace IAConector.Application.Modules.ChatAssistant.Scopes;

internal interface IConversationScope {
    string? PromptAddendum { get; }

    string ResolveSession(string toolName, string? requested);

    void EnsureAllowed(string toolName);
}
