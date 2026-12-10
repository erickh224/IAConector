using System.Globalization;

namespace IAConector.Application.Modules.ChatAssistant.Scopes;

/// <summary>
/// Tema de una sesión: la sesión es la del tema sin que el usuario diga su número. Leer cualquier sesión se
/// permite (sirve para pasarle contexto); escribir, cerrar o cambiar el modo, solo en esta. Abrir sesiones nuevas
/// queda para el tema General.
/// </summary>
internal sealed class SessionConversationScope : IConversationScope {

    private readonly string _paneId;
    private readonly string _name;
    private readonly int? _number;

    /// <param name="number">Número actual en el radar; null si la sesión ya no está abierta.</param>
    public SessionConversationScope(string paneId, string name, int? number) {
        _paneId = paneId;
        _name = name;
        _number = number;
    }

    public string PaneId => _paneId;

    public string PromptAddendum =>
        $" Este mensaje llega desde el tema de la sesión «{_name}» (pane_id {_paneId}) del grupo de temas de Telegram. " +
        "Todo lo que pida el usuario en este tema se refiere a esa sesión: no le preguntes el número ni la busques en el radar; " +
        $"usa session='{_paneId}' en las herramientas de herdr. Si el usuario escribe algo para el agente de esa sesión " +
        $"(una instrucción o la respuesta a lo que preguntó), delégalo con {HerdrClaudeTools.DelegateTask} en esa sesión; " +
        $"el usuario lo aprueba con los botones. Para ver en qué va, usa {HerdrClaudeTools.ReadSession} de esa sesión. " +
        "Desde este tema solo puedes escribir en esta sesión; para actuar en otra o abrir una nueva, pide que lo haga desde el tema General." +
        (_number == null ? " La sesión ya no está abierta en herdr: si piden actuar sobre ella, avísalo." : string.Empty);

    public string ResolveSession(string toolName, string? requested) {
        EnsureAllowed(toolName);
        if(string.IsNullOrWhiteSpace(requested) || IsThisSession(requested)) {
            return _paneId;
        }

        if(HerdrClaudeTools.RequiresApproval(toolName)) {
            throw new InvalidOperationException(
                $"Desde el tema de «{_name}» solo se puede actuar sobre esa sesión. Para la sesión '{requested.Trim()}' usa el tema General o el tema de esa sesión.");
        }

        return requested.Trim();
    }

    public void EnsureAllowed(string toolName) {
        if(toolName == HerdrClaudeTools.CreateSession) {
            throw new InvalidOperationException($"Desde el tema de «{_name}» no se abren sesiones nuevas: pídelo en el tema General.");
        }
    }

    private bool IsThisSession(string requested) {
        var selector = requested.Trim();
        if(string.Equals(selector, _paneId, StringComparison.OrdinalIgnoreCase)) {
            return true;
        }

        return _number != null
            && int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number == _number;
    }
}
