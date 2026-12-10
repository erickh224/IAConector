namespace IAConector.Application.Modules.ChatAssistant.Scopes;

internal sealed class GeneralConversationScope : IConversationScope {

    public static readonly GeneralConversationScope Instance = new();

    private GeneralConversationScope() {
    }

    public string? PromptAddendum => null;

    public string ResolveSession(string toolName, string? requested) {
        return string.IsNullOrWhiteSpace(requested)
            ? throw new InvalidOperationException("Falta 'session'.")
            : requested.Trim();
    }

    public void EnsureAllowed(string toolName) {
    }
}
