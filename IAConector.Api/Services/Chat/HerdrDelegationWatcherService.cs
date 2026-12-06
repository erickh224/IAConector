using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Api.Services.Chat;

public sealed class HerdrDelegationWatcherService : BackgroundService {

    private readonly IHerdrDelegationCoordinator _coordinator;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly ILogger<HerdrDelegationWatcherService> _logger;

    public HerdrDelegationWatcherService(
        IHerdrDelegationCoordinator coordinator,
        IOptionsMonitor<HerdrSessionsOptions> options,
        ILogger<HerdrDelegationWatcherService> logger) {
        _coordinator = coordinator;
        _options = options;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        while(!stoppingToken.IsCancellationRequested) {
            var options = _options.CurrentValue;
            try {
                if(options.Enabled) {
                    await _coordinator.TickAsync(stoppingToken);
                }
            } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                break;
            } catch(Exception ex) {
                _logger.LogError(ex, "Falló el seguimiento de delegaciones de herdr.");
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(1, options.DelegationPollSeconds)), stoppingToken);
        }
    }
}
