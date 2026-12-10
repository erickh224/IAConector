namespace IAConector.Abstractions.Herdr;

/// <summary>
/// Falla de herdr con un mensaje corto, en español y listo para mostrar. Hereda de InvalidOperationException para que
/// quien ya atrapaba esa excepción la siga atrapando; Kind permite reaccionar distinto (por ejemplo, a un panel que ya no existe).
/// </summary>
public sealed class HerdrException : InvalidOperationException {

    public HerdrException(HerdrErrorKind kind, string message, Exception? innerException = null) : base(message, innerException) {
        Kind = kind;
    }

    public HerdrErrorKind Kind { get; }
}
