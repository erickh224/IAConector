namespace IAConector.Abstractions.Chat;

/// <summary>
/// Mantiene "escribiendo…" en una conversación (o tema) mientras un agente trabaja, más allá del turno que lo
/// disparó: el indicador se repite solo hasta que se libera el handle o pasa el tope de duración. Dos handles sobre la
/// misma conversación comparten el mismo indicador.
/// </summary>
public interface IChatTypingKeeper {
    ChatChannel Channel { get; }

    IDisposable Start(string conversationId);
}
