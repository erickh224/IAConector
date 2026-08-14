namespace IAConector.Application.Exceptions;

public class CustomNotFoundException : Exception {
    public CustomNotFoundException() { }
    public CustomNotFoundException(string valMessage) : base(valMessage) { }
    public CustomNotFoundException(string valMessage, Exception valExeption) : base(valMessage, valExeption) { }
}