using System.Globalization;

namespace IAConector.Application.Modules.ChatAssistant.Scopes;

/// <summary>
/// Tema de una sesión: la sesión es la del tema sin que el usuario diga su número. Leer cualquier sesión se
/// permite (sirve para pasarle contexto); escribir, cerrar o cambiar el modo, solo en esta. Abrir sesiones nuevas
/// queda para el tema General. La sesión se identifica por su terminal (herdr recicla los pane_id); el pane solo
/// identifica los temas guardados antes de conocer la terminal. Un tema cerrado no actúa sobre ninguna sesión.
/// </summary>
internal sealed class SessionConversationScope : IConversationScope {

    private readonly string _paneId;
    private readonly string _terminalId;
    private readonly string _name;
    private readonly int? _number;
    private readonly bool _closed;

    /// <param name="number">Número actual en el radar; null si la sesión ya no está abierta.</param>
    /// <param name="closed">El tema ya no corresponde a una sesión viva (cerrado, borrado o silenciado).</param>
    public SessionConversationScope(string paneId, string terminalId, string name, int? number, bool closed = false) {
        _paneId = paneId;
        _terminalId = terminalId;
        _name = name;
        _number = closed ? null : number;
        _closed = closed;
    }

    public string PaneId => _paneId;

    public string TerminalId => _terminalId;

    public string Name => _name;

    public int? Number => _number;

    public bool IsClosed => _closed;

    /// <summary>Cómo se nombra la sesión ante herdr: la terminal y, sin ella, el pane.</summary>
    public string Selector => _terminalId.Length > 0 ? _terminalId : _paneId;

    public string PromptAddendum => _closed
        ? $" Este mensaje llega desde el tema de la sesión «{_name}», que ya está cerrada. No escribas en ninguna sesión desde este tema: " +
          "si piden algo de esa sesión, avisa que está cerrada y que para trabajar con otra usen el tema General o el tema de esa otra sesión."
        : $" Este mensaje llega desde el tema de la sesión «{_name}» (session '{Selector}') del grupo de temas de Telegram. " +
          "Todo lo que pida el usuario en este tema se refiere a esa sesión: no le preguntes el número ni la busques en el radar; " +
          $"usa session='{Selector}' en las herramientas de herdr. Si el usuario escribe algo para el agente de esa sesión " +
          $"(una instrucción o la respuesta a lo que preguntó), delégalo con {HerdrClaudeTools.DelegateTask} en esa sesión; " +
          $"el usuario lo aprueba con los botones. Para ver en qué va, usa {HerdrClaudeTools.ReadSession} de esa sesión. " +
          "Desde este tema solo puedes escribir en esta sesión; para actuar en otra o abrir una nueva, pide que lo haga desde el tema General." +
          (_number == null ? " La sesión ya no está abierta en herdr: si piden actuar sobre ella, avísalo." : string.Empty);

    public string ResolveSession(string toolName, string? requested) {
        EnsureAllowed(toolName);
        if(string.IsNullOrWhiteSpace(requested) || IsThisSession(requested)) {
            return _closed
                ? throw new InvalidOperationException($"La sesión «{_name}» está cerrada: este tema ya no actúa sobre ella.")
                : Selector;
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
        if(string.Equals(selector, _paneId, StringComparison.OrdinalIgnoreCase)
            || (_terminalId.Length > 0 && string.Equals(selector, _terminalId, StringComparison.Ordinal))) {
            return true;
        }

        return _number != null
            && int.TryParse(selector.TrimStart('#'), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number == _number;
    }
}
