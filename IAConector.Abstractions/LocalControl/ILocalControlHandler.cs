namespace IAConector.Abstractions.LocalControl;

public interface ILocalControlHandler {
    Task<LocalControlResponse> HandleAsync(LocalControlRequest request, CancellationToken cancellationToken = default);
}
