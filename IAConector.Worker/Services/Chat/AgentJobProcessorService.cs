using IAConector.Application.Options;
using IAConector.Application.Services.Agents;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.Options;

namespace IAConector.Worker.Services.Chat;

public sealed class AgentJobProcessorService : BackgroundService {

    private readonly string _processId = $"{Environment.MachineName}:{Environment.ProcessId}";
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AgentJobProcessorOptions _options;
    private readonly ILogger<AgentJobProcessorService> _logger;
    private readonly AgentJobRunner _runner;

    public AgentJobProcessorService(
        IServiceScopeFactory scopeFactory,
        IOptions<AgentJobProcessorOptions> options,
        TimeProvider timeProvider,
        ILogger<AgentJobProcessorService> logger) {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
        _runner = new AgentJobRunner(scopeFactory, timeProvider, logger);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        var pollingInterval = TimeSpan.FromSeconds(Math.Max(1, _options.PollingIntervalSeconds));
        var leaseDuration = TimeSpan.FromMinutes(Math.Max(1, _options.LeaseDurationMinutes));
        var reapEveryEmptyPolls = Math.Max(1, _options.ReapEveryNEmptyPolls);
        var workers = Math.Max(1, _options.MaxConcurrency);

        _logger.LogInformation(
            "AgentJobProcessorService iniciado. proceso={Worker} workers={Workers} polling={PollingSeconds}s lease={LeaseMinutes}m",
            _processId, workers, pollingInterval.TotalSeconds, leaseDuration.TotalMinutes);

        await ReapExpiredLeasesAsync(stoppingToken);
        await RecoverOrphansAsync(stoppingToken);

        await Task.WhenAll(Enumerable.Range(1, workers).Select(index =>
            RunWorkerAsync($"{_processId}:{index}", reapsLeases: index == 1, pollingInterval, leaseDuration, reapEveryEmptyPolls, stoppingToken)));

        _logger.LogInformation("AgentJobProcessorService detenido.");
    }

    private async Task RunWorkerAsync(
        string workerId,
        bool reapsLeases,
        TimeSpan pollingInterval,
        TimeSpan leaseDuration,
        int reapEveryEmptyPolls,
        CancellationToken stoppingToken) {
        var emptyPolls = 0;
        while(!stoppingToken.IsCancellationRequested) {
            try {
                var processed = await ProcessNextAsync(workerId, leaseDuration, stoppingToken);
                if(!processed) {
                    emptyPolls++;
                    if(reapsLeases && emptyPolls >= reapEveryEmptyPolls) {
                        if(await _runner.FlushPendingAsync(stoppingToken)) {
                            await ReapExpiredLeasesAsync(stoppingToken);
                        }
                        emptyPolls = 0;
                    }
                    await Task.Delay(pollingInterval, stoppingToken);
                } else {
                    emptyPolls = 0;
                }
            } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                break;
            } catch(Exception ex) {
                _logger.LogError(ex, "Error crítico en AgentJobProcessorService (worker {Worker})", workerId);
                try {
                    await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                } catch(OperationCanceledException) {
                    break;
                }
            }
        }
    }

    private async Task RecoverOrphansAsync(CancellationToken cancellationToken) {
        using var scope = _scopeFactory.CreateScope();
        var jobQueue = scope.ServiceProvider.GetRequiredService<IAgentJobQueue>();
        var recovered = await jobQueue.RecoverOrphansAsync($"{Environment.MachineName}:", $"{_processId}:", cancellationToken);
        if(recovered > 0) {
            _logger.LogWarning("Se recuperaron {Count} job(s) que quedaron corriendo en un proceso anterior.", recovered);
        }
    }

    private async Task ReapExpiredLeasesAsync(CancellationToken cancellationToken) {
        using var scope = _scopeFactory.CreateScope();
        var jobQueue = scope.ServiceProvider.GetRequiredService<IAgentJobQueue>();
        var reaped = await jobQueue.ReapExpiredLeasesAsync($"{_processId}:", cancellationToken);
        if(reaped > 0) {
            _logger.LogWarning("Se recuperaron {Count} job(s) con lease vencido (worker caído a mitad de proceso).", reaped);
        }
    }

    private async Task<bool> ProcessNextAsync(string workerId, TimeSpan leaseDuration, CancellationToken stoppingToken) {
        using var claimScope = _scopeFactory.CreateScope();
        var claimJobQueue = claimScope.ServiceProvider.GetRequiredService<IAgentJobQueue>();
        var claimed = await claimJobQueue.ClaimNextAsync(workerId, leaseDuration, stoppingToken);
        if(claimed == null) {
            return false;
        }

        await _runner.RunAsync(claimed, workerId, leaseDuration, stoppingToken);
        return true;
    }
}
