using IAConector.Abstractions.Persistence;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Services.Maintenance;

public sealed class DataRetentionService : BackgroundService {

    public static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly RetentionOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DataRetentionService> _logger;

    public DataRetentionService(IServiceScopeFactory scopeFactory, IOptions<RetentionOptions> options, TimeProvider timeProvider, ILogger<DataRetentionService> logger) {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public bool Enabled => _options.Days > 0;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        if(!Enabled) {
            _logger.LogInformation("Retención apagada (Retention:Days = {Days}): el historial no se borra.", _options.Days);
            return;
        }

        using var timer = new PeriodicTimer(Interval, _timeProvider);
        do {
            await PurgeOnceAsync(stoppingToken);
        } while(await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task<DataRetentionResult?> PurgeOnceAsync(CancellationToken cancellationToken) {
        if(!Enabled) {
            return null;
        }

        var cutoff = _timeProvider.GetUtcNow().UtcDateTime - TimeSpan.FromDays(_options.Days);
        try {
            using var scope = _scopeFactory.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<IDataRetentionStore>();
            var pendingCutoff = _timeProvider.GetUtcNow().UtcDateTime - ChatIdentityLimits.PendingLifetime;
            var result = await store.PurgeOlderThanAsync(cutoff, pendingCutoff, cancellationToken);
            if(result.Total > 0) {
                _logger.LogInformation(
                    "Retención de {Days} días: se borraron {Total} registros anteriores a {Cutoff:u} ({Result}).", _options.Days, result.Total, cutoff, result);
            }
            return result;
        } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
            _logger.LogWarning(ex, "No se pudo aplicar la retención de datos; se reintenta en {Interval}.", Interval);
            return null;
        }
    }
}
