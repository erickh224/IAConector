namespace IAConector.Abstractions.Chat;

public sealed class ChatPartialDeliveryException : Exception {
    public ChatPartialDeliveryException(int deliveredParts, int totalParts, Exception innerException)
        : base($"Se entregaron {deliveredParts} de {totalParts} partes: {innerException.Message}", innerException) {
        DeliveredParts = deliveredParts;
        TotalParts = totalParts;
    }

    public int DeliveredParts { get; }

    public int TotalParts { get; }
}
