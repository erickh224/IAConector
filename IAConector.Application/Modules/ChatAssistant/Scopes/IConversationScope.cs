namespace IAConector.Application.Modules.ChatAssistant.Scopes;

/// <summary>
/// Estrategia según el tema de origen del mensaje. General: la vista global de siempre (chat privado, tema
/// General o un tema sin sesión). Session: el tema de una sesión de herdr, que acota el asistente a ella.
/// </summary>
internal interface IConversationScope {
    /// <summary>Instrucciones que se suman al prompt de sistema; null si no cambia nada.</summary>
    string? PromptAddendum { get; }

    /// <summary>
    /// La sesión sobre la que actúa una herramienta de herdr, a partir de la que pidió el modelo (puede venir vacía).
    /// Lanza InvalidOperationException si el alcance no permite esa herramienta o esa sesión.
    /// </summary>
    string ResolveSession(string toolName, string? requested);

    /// <summary>Lanza InvalidOperationException si el alcance no permite la herramienta.</summary>
    void EnsureAllowed(string toolName);
}
