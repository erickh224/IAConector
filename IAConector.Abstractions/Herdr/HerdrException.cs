namespace IAConector.Abstractions.Herdr;

public sealed class HerdrException : InvalidOperationException {

    public HerdrException(HerdrErrorKind kind, string message, Exception? innerException = null) : base(message, innerException) {
        Kind = kind;
    }

    public HerdrErrorKind Kind { get; }
}
