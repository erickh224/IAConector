using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Worker.Services.Chat;

public sealed class HerdrActivityWatcherService : BackgroundService {

    private const int _minPollSeconds = 5;

    private readonly IHerdrActivityMonitor _monitor;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly ILogger<HerdrActivityWatcherService> _logger;

    public HerdrActivityWatcherService(
        IHerdrActivityMonitor monitor,
        IOptionsMonitor<HerdrSessionsOptions> options,
        ILogger<HerdrActivityWatcherService> logger) {
        _monitor = monitor;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        while(!stoppingToken.IsCancellationRequested) {
            var options = _options.CurrentValue;
            try {
                if(options.Enabled && options.ActivityNotificationsEnabled) {
                    await _monitor.TickAsync(stoppingToken);
                }
            } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                break;
            } catch(Exception ex) {
                _logger.LogError(ex, "Falló la vigilancia de actividad de las sesiones de herdr.");
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(_minPollSeconds, options.ActivityPollSeconds)), stoppingToken);
        }
    }
}
