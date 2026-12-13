using System.Net;
using IAConector.Application.Options;
using IAConector.Application.Services.Http;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.Options;

namespace IAConector.Worker.Http;

public sealed class OnDemandHttpServer : IHostedService, IDisposable {

    public const long MaxRequestBodyBytes = 1024 * 1024;

    private readonly IServiceProvider _services;
    private readonly InboundHttpOptions _options;
    private readonly IReadOnlyList<string> _permanentReasons;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<OnDemandHttpServer> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IHttpApplication<HttpContext>? _application;
    private KestrelServer? _listener;

    public OnDemandHttpServer(IServiceProvider services, IOptions<InboundHttpOptions> options, IConfiguration configuration, ILoggerFactory loggerFactory) {
        _services = services;
        _options = options.Value;
        _permanentReasons = InboundHttpPlan.PermanentReasons(configuration);
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<OnDemandHttpServer>();
    }

    public async Task StartAsync(CancellationToken cancellationToken) {
        await _lock.WaitAsync(cancellationToken);
        try {
            if(_permanentReasons.Count == 0) {
                _logger.LogInformation("Sin puerto HTTP abierto: Telegram no usa webhook.");
                return;
            }

            await OpenListenerAsync(string.Join(", ", _permanentReasons), cancellationToken);
        } finally {
            _lock.Release();
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken) {
        await _lock.WaitAsync(cancellationToken);
        try {
            await CloseListenerAsync(cancellationToken);
        } finally {
            _lock.Release();
        }
    }

    public void Dispose() {
        _listener?.Dispose();
        _listener = null;
    }

    private async Task OpenListenerAsync(string reason, CancellationToken cancellationToken) {
        var address = _options.ResolveAddress() ?? throw new ArgumentException($"Http:BindAddress no es una IP válida: «{_options.BindAddress}».");
        var kestrelOptions = new KestrelServerOptions { ApplicationServices = _services, AddServerHeader = false };
        kestrelOptions.Limits.MaxRequestBodySize = MaxRequestBodyBytes;
        kestrelOptions.Listen(address, _options.Port);

        var tcpTransport = new SocketTransportFactory(Options.Create(new SocketTransportOptions()), _loggerFactory);
        var listener = new KestrelServer(Options.Create(kestrelOptions), tcpTransport, _loggerFactory);
        try {
            _application ??= InboundHttpApplication.Create(_services);
            await listener.StartAsync(_application, cancellationToken);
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
}