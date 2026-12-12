using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Worker.Services.Chat;

public sealed class HerdrControllerWatcherService : BackgroundService {

    private static readonly TimeSpan _retryAfterError = TimeSpan.FromMinutes(1);

    private readonly IHerdrControllerKeeper _keeper;
    private readonly ILogger<HerdrControllerWatcherService> _logger;

    public HerdrControllerWatcherService(IHerdrControllerKeeper keeper, ILogger<HerdrControllerWatcherService> logger) {
        _keeper = keeper;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        while(!stoppingToken.IsCancellationRequested) {
            TimeSpan delay;
            try {
                delay = await _keeper.CheckAsync(stoppingToken);
            } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                break;
            } catch(Exception ex) {
                _logger.LogError(ex, "Falló la revisión de la sesión controlador de herdr.");
                delay = _retryAfterError;
            }

            await Task.Delay(delay, stoppingToken);
        }
    }
}
