using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Options;
using Maxxa.Shared.Abstractions.Persistence;
using Microsoft.Extensions.Options;

namespace IAConector.Api.Services.Chat;

/// <summary>
/// Toma jobs de <c>agent_jobs</c> de a uno y los procesa llamando a <see cref="IChatAssistantAppService"/>
/// (la misma llamada que antes disparaba el <c>Task.Run</c>). El claim es atómico a nivel de fila
/// (<see cref="IAgentJobQueue.ClaimNextAsync"/>), así que sirve aunque corra más de una instancia.
/// </summary>
public sealed class AgentJobProcessorService : BackgroundService {

    private readonly string _workerId = $"{Environment.MachineName}:{Environment.ProcessId}";
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly AgentJobProcessorOptions _options;
    private readonly ILogger<AgentJobProcessorService> _logger;

    public AgentJobProcessorService(
        IServiceScopeFactory scopeFactory,
        IOptions<AgentJobProcessorOptions> options,
        ILogger<AgentJobProcessorService> logger) {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken) {
        var pollingInterval = TimeSpan.FromSeconds(Math.Max(1, _options.PollingIntervalSeconds));
        var leaseDuration = TimeSpan.FromMinutes(Math.Max(1, _options.LeaseDurationMinutes));
        var reapEveryEmptyPolls = Math.Max(1, _options.ReapEveryNEmptyPolls);

        _logger.LogInformation(
            "AgentJobProcessorService iniciado. worker={Worker} polling={PollingSeconds}s lease={LeaseMinutes}m",
            _workerId, pollingInterval.TotalSeconds, leaseDuration.TotalMinutes);

        // Al arrancar: jobs que quedaron "running" de una corrida anterior (crash, redeploy)
        // con el lease ya vencido vuelven a la cola en vez de quedar huérfanos para siempre.
        await ReapExpiredLeasesAsync(stoppingToken);

        var emptyPolls = 0;
        while(!stoppingToken.IsCancellationRequested) {
            try {
                var processed = await ProcessNextAsync(leaseDuration, stoppingToken);
                if(!processed) {
                    emptyPolls++;
                    if(emptyPolls >= reapEveryEmptyPolls) {
                        await ReapExpiredLeasesAsync(stoppingToken);
                        emptyPolls = 0;
                    }
                    await Task.Delay(pollingInterval, stoppingToken);
                } else {
                    emptyPolls = 0;
                }
            } catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested) {
                break;
            } catch(Exception ex) {
                _logger.LogError(ex, "Error crítico en AgentJobProcessorService");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }

        _logger.LogInformation("AgentJobProcessorService detenido.");
    }

    private async Task ReapExpiredLeasesAsync(CancellationToken cancellationToken) {
        using var scope = _scopeFactory.CreateScope();
        var jobQueue = scope.ServiceProvider.GetRequiredService<IAgentJobQueue>();
        var reaped = await jobQueue.ReapExpiredLeasesAsync(cancellationToken);
        if(reaped > 0) {
            _logger.LogWarning("Se recuperaron {Count} job(s) con lease vencido (worker caído a mitad de proceso).", reaped);
        }
    }

    /// <summary>Reclama y procesa un job. Devuelve false si no había ninguno pendiente.</summary>
    private async Task<bool> ProcessNextAsync(TimeSpan leaseDuration, CancellationToken stoppingToken) {
        using var claimScope = _scopeFactory.CreateScope();
        var claimJobQueue = claimScope.ServiceProvider.GetRequiredService<IAgentJobQueue>();
        var claimed = await claimJobQueue.ClaimNextAsync(_workerId, leaseDuration, stoppingToken);
        if(claimed == null) {
            return false;
        }

        using var jobScope = _scopeFactory.CreateScope();
        var chatAssistantAppService = jobScope.ServiceProvider.GetRequiredService<IChatAssistantAppService>();
        var jobQueue = jobScope.ServiceProvider.GetRequiredService<IAgentJobQueue>();

        try {
            // HandleInboundAsync ya envía la respuesta (o el mensaje de error) por el canal
            // correspondiente; acá sólo importa si terminó sin explotar.
            await chatAssistantAppService.HandleInboundAsync(claimed.Message, stoppingToken);
            await jobQueue.CompleteAsync(claimed.Id, stoppingToken);
        } catch(Exception ex) {
            _logger.LogError(
                ex, "Job {JobId} falló (intento {Attempt}/{MaxAttempts}) canal={Channel}",
                claimed.Id, claimed.Attempts, claimed.MaxAttempts, claimed.Message.Channel);
            await jobQueue.FailAsync(claimed.Id, GetFullErrorMessage(ex), stoppingToken);
        }

        return true;
    }

    private static string GetFullErrorMessage(Exception ex) {
        var messages = new List<string>();
        var current = ex;
        while(current != null) {
            if(!string.IsNullOrWhiteSpace(current.Message)) {
                messages.Add(current.Message);
            }
            current = current.InnerException;
        }
        return string.Join(" | ", messages.Distinct());
    }
}
