using System.Net;
using IAConector.Application.Options;
using IAConector.Application.Services.Http;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Connections;
using Microsoft.Extensions.Options;

namespace IAConector.Api.Services.Http;

/// <summary>
/// El servidor HTTP de la app, que en vez de Kestrel fijo abre un Kestrel solo cuando hace falta: al arrancar si hay
/// un webhook habilitado (y no lo cierra), o mientras una conexión OAuth de MCP espera su callback.
/// </summary>
public sealed class OnDemandHttpServer : IServer, IInboundHttpGate {

    public static readonly TimeSpan CloseGrace = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);
    public const long MaxRequestBodyBytes = 1024 * 1024;

    private readonly IServiceProvider _services;
    private readonly InboundHttpOptions _options;
    private readonly IReadOnlyList<string> _permanentReasons;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<OnDemandHttpServer> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly InboundHttpLeases _leases = new();
    private readonly CancellationTokenSource _stopping = new();
    private Func<IServer, CancellationToken, Task>? _startApplication;
    private KestrelServer? _listener;

    public OnDemandHttpServer(IServiceProvider services, IOptions<InboundHttpOptions> options, IConfiguration configuration, TimeProvider timeProvider, ILogger<OnDemandHttpServer> logger) {
        _services = services;
        _options = options.Value;
        _permanentReasons = InboundHttpPlan.PermanentReasons(configuration);
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public IFeatureCollection Features { get; } = new FeatureCollection();

    public async Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull {
        _startApplication = (server, token) => server.StartAsync(application, token);
        if(_permanentReasons.Count == 0) {
            _logger.LogInformation("Sin puerto HTTP abierto: ningún canal usa webhook. Se abre solo mientras una conexión OAuth de MCP espera su respuesta.");
            return;
        }

        await _lock.WaitAsync(cancellationToken);
        try {
            await OpenListenerAsync(string.Join(", ", _permanentReasons), cancellationToken);
        } finally {
            _lock.Release();
        }
    }

    public async Task<bool> HoldAsync(string key, TimeSpan duration, CancellationToken cancellationToken = default) {
        await _lock.WaitAsync(cancellationToken);
        try {
            if(_startApplication == null) {
                return false;
            }

            if(_listener == null) {
                try {
                    await OpenListenerAsync("conexión OAuth de MCP", cancellationToken);
                } catch(Exception ex) when(ex is IOException or InvalidOperationException or ArgumentException) {
                    _logger.LogError("No pude abrir el puerto HTTP {Port} para la conexión OAuth de MCP: {Error}", _options.Port, ex.Message);
                    return false;
                }
            }

            _leases.Hold(key, _timeProvider.GetUtcNow() + duration);
        } finally {
            _lock.Release();
        }

        ScheduleCloseCheck(duration);
        return true;
    }

    public void Release(string key) {
        _leases.Release(key);
        ScheduleCloseCheck(CloseGrace);
    }

    public async Task StopAsync(CancellationToken cancellationToken) {
        _stopping.Cancel();
        await _lock.WaitAsync(cancellationToken);
        try {
            await CloseListenerAsync(cancellationToken);
        } finally {
            _lock.Release();
        }
    }

    public void Dispose() {
        _stopping.Cancel();
        _listener?.Dispose();
        _listener = null;
    }

    private async Task OpenListenerAsync(string reason, CancellationToken cancellationToken) {
        var address = _options.ResolveAddress() ?? throw new ArgumentException($"Http:BindAddress no es una IP válida: «{_options.BindAddress}».");
        var kestrelOptions = new KestrelServerOptions { ApplicationServices = _services, AddServerHeader = false };
        kestrelOptions.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
        kestrelOptions.Listen(address, _options.Port);

        var listener = new KestrelServer(Microsoft.Extensions.Options.Options.Create(kestrelOptions), TcpTransport(new IPEndPoint(address, _options.Port)), _services.GetRequiredService<ILoggerFactory>());
        try {
            await _startApplication!(listener, cancellationToken);
        } catch {
            listener.Dispose();
            throw;
        }

        _listener = listener;
        if(IPAddress.IsLoopback(address)) {
            _logger.LogInformation("Puerto HTTP abierto en http://{Address}:{Port}, solo para esta máquina ({Reason}).", address, _options.Port, reason);
        } else {
            _logger.LogWarning("Puerto HTTP abierto en http://{Address}:{Port}, visible desde la red ({Reason}). Si un túnel o proxy en esta máquina basta, deja Http:BindAddress en 127.0.0.1.", address, _options.Port, reason);
        }
    }

    private IConnectionListenerFactory TcpTransport(IPEndPoint endpoint) {
        var factories = _services.GetServices<IConnectionListenerFactory>().ToList();
        return factories.FirstOrDefault(f => f is IConnectionListenerFactorySelector selector && selector.CanBind(endpoint))
            ?? factories.FirstOrDefault(f => f is not IConnectionListenerFactorySelector)
            ?? throw new InvalidOperationException("No hay transporte TCP registrado para Kestrel.");
    }

    private async Task CloseListenerAsync(CancellationToken cancellationToken) {
        if(_listener == null) {
            return;
        }

        var listener = _listener;
        _listener = null;
        try {
            await listener.StopAsync(cancellationToken);
        } finally {
            listener.Dispose();
        }
    }

    private void ScheduleCloseCheck(TimeSpan delay) {
        if(_permanentReasons.Count > 0) {
            return;
        }

        _ = Task.Run(async () => {
            try {
                await Task.Delay(delay, _timeProvider, _stopping.Token);
                await CloseIfIdleAsync(_stopping.Token);
            } catch(OperationCanceledException) {
            } catch(Exception ex) {
                _logger.LogWarning("No pude cerrar el puerto HTTP: {Error}", ex.Message);
            }
        });
    }

    private async Task CloseIfIdleAsync(CancellationToken cancellationToken) {
        await _lock.WaitAsync(cancellationToken);
        try {
            if(_listener == null || _leases.AnyActive(_timeProvider.GetUtcNow())) {
                return;
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CloseTimeout);
            await CloseListenerAsync(timeout.Token);
            _logger.LogInformation("Puerto HTTP cerrado: ya nada lo necesita.");
        } finally {
            _lock.Release();
        }
    }
}
