using IAConector.Infra.LocalControl;

namespace IAConector.Worker.Services.Admin;

public sealed class LocalControlHostedService : BackgroundService {

    private readonly LocalControlServer _server;
    private readonly ILogger<LocalControlHostedService> _logger;

    public LocalControlHostedService(LocalControlServer server, ILogger<LocalControlHostedService> logger) {
        _server = server;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        try {
            await Task.WhenAll(_server.RunAsync(stoppingToken), AnnounceAsync());
        } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
        } catch(Exception ex) {
            _logger.LogError("No pude abrir el canal local de administración en {Address}: {Error}. El bot sigue funcionando sin él.", _server.Endpoint.Address, ex.Message);
        }
    }

    private async Task AnnounceAsync() {
        await _server.Listening;
        _logger.LogInformation("Canal local de administración abierto en {Address}, solo para tu usuario.", _server.Endpoint.Address);
    }
}
