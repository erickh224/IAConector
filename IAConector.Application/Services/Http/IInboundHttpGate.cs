namespace IAConector.Application.Services.Http;

public interface IInboundHttpGate {
    Task<bool> HoldAsync(string key, TimeSpan duration, CancellationToken cancellationToken = default);

    void Release(string key);
}
