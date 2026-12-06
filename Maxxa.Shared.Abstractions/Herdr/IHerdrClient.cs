namespace Maxxa.Shared.Abstractions.Herdr;

public interface IHerdrClient {
    Task<IReadOnlyList<HerdrAgent>> ListAgentsAsync(CancellationToken cancellationToken = default);

    Task<string> ReadAsync(string paneId, int lines, HerdrReadSource source, CancellationToken cancellationToken = default);
}
