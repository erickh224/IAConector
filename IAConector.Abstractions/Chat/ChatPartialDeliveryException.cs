namespace IAConector.Abstractions.Chat;

/// <summary>
/// Un texto partido en varios mensajes se cortó a mitad: <see cref="DeliveredParts"/> ya salieron (contando las que
/// se saltaron con <c>SkipParts</c>), así que un reintento debe mandar solo desde ahí.
/// </summary>
public sealed class ChatPartialDeliveryException : Exception {
    public ChatPartialDeliveryException(int deliveredParts, int totalParts, Exception innerException)
        : base($"Se entregaron {deliveredParts} de {totalParts} partes: {innerException.Message}", innerException) {
        DeliveredParts = deliveredParts;
        TotalParts = totalParts;
    }

    public int DeliveredParts { get; }

    public int TotalParts { get; }
}
