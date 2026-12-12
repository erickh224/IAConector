namespace IAConector.Infra.LocalControl;

public sealed class LocalControlUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class LocalControlProtocolException(string message, Exception? inner = null) : Exception(message, inner);
