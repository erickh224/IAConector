using System.Collections.Concurrent;
using System.Text.Json;
using IAConector.Abstractions.LocalControl;
using Microsoft.Extensions.Logging;

namespace IAConector.Infra.LocalControl;

public sealed class LocalControlServer {

    private static readonly TimeSpan _acceptRetryDelay = TimeSpan.FromMilliseconds(200);

    private readonly LocalControlEndpoint _endpoint;
    private readonly ILocalControlHandler _handler;
    private readonly LocalControlServerOptions _options;
    private readonly ILogger _logger;
    private readonly TaskCompletionSource _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public LocalControlServer(LocalControlEndpoint endpoint, ILocalControlHandler handler, LocalControlServerOptions options, ILogger logger) {
        _endpoint = endpoint;
        _handler = handler;
        _options = options with { MaxConnections = Math.Clamp(options.MaxConnections, 1, LocalControlServerOptions.MaxAllowedConnections) };
        _logger = logger;
    }

    public LocalControlEndpoint Endpoint => _endpoint;

    public Task Listening => _listening.Task;

    public async Task RunAsync(CancellationToken cancellationToken) {
        IConnectionListener listener;
        try {
            listener = CreateListener();
        } catch(Exception ex) {
            _listening.TrySetException(ex);
            throw;
        }

        var connections = new ConcurrentDictionary<Task, bool>();
        using var slots = new SemaphoreSlim(_options.MaxConnections, _options.MaxConnections);
        await using(listener) {
            _listening.TrySetResult();
            try {
                await AcceptLoopAsync(listener, slots, connections, cancellationToken);
            } finally {
                await Task.WhenAll(connections.Keys);
            }
        }
    }

    private async Task AcceptLoopAsync(IConnectionListener listener, SemaphoreSlim slots, ConcurrentDictionary<Task, bool> connections, CancellationToken cancellationToken) {
        while(!cancellationToken.IsCancellationRequested) {
            try {
                await slots.WaitAsync(cancellationToken);
            } catch(OperationCanceledException) {
                return;
            }

            Stream stream;
            try {
                stream = await listener.AcceptAsync(cancellationToken);
            } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
                slots.Release();
                return;
            } catch(Exception ex) {
                slots.Release();
                _logger.LogWarning("El canal local de administración no pudo aceptar una conexión: {Error}", ex.Message);
                try {
                    await Task.Delay(_acceptRetryDelay, cancellationToken);
                } catch(OperationCanceledException) {
                    return;
                }

                continue;
            }

            var connection = ServeAsync(stream, slots, cancellationToken);
            connections[connection] = true;
            _ = connection.ContinueWith(done => connections.TryRemove(done, out _), TaskScheduler.Default);
        }
    }

    private IConnectionListener CreateListener() {
        if(OperatingSystem.IsWindows()) {
            return new NamedPipeListener(_endpoint.Name, _options.MaxConnections);
        }

        return new UnixSocketListener(_endpoint.SocketPath!, _options.MaxConnections);
    }

    private async Task ServeAsync(Stream stream, SemaphoreSlim slots, CancellationToken cancellationToken) {
        try {
            await using(stream) {
                var reader = new LineReader(stream, _options.MaxRequestBytes);
                while(!cancellationToken.IsCancellationRequested) {
                    var line = await reader.ReadAsync(_options.IdleTimeout, _options.ReadTimeout, cancellationToken);
                    if(line.Status is LineStatus.End or LineStatus.TimedOut) {
                        return;
                    }

                    if(line.Status == LineStatus.TooLarge) {
                        await WriteAsync(stream, LocalControlResponse.Failure(null, LocalControlErrorCodes.TooLarge, $"El pedido supera el máximo de {_options.MaxRequestBytes / 1024} KB."), cancellationToken);
                        return;
                    }

                    await WriteAsync(stream, await HandleLineAsync(line.Line!, cancellationToken), cancellationToken);
                }
            }
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
        } catch(IOException) {
        } catch(Exception ex) {
            _logger.LogWarning("Se cortó una conexión del canal local de administración: {Error}", ex.Message);
        } finally {
            slots.Release();
        }
    }

    private async Task<LocalControlResponse> HandleLineAsync(byte[] line, CancellationToken cancellationToken) {
        LocalControlRequest? request;
        try {
            request = JsonSerializer.Deserialize<LocalControlRequest>(line, LocalControlProtocol.Json);
        } catch(JsonException) {
            return LocalControlResponse.Failure(null, LocalControlErrorCodes.BadRequest, "El pedido no es un objeto JSON válido de una línea con «v» y «op».");
        }

        if(request == null) {
            return LocalControlResponse.Failure(null, LocalControlErrorCodes.BadRequest, "El pedido está vacío.");
        }

        _logger.LogDebug("Canal local: pedido {Operation} ({RequestId}).", request.Op, request.Id);
        try {
            return await _handler.HandleAsync(request, cancellationToken);
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        } catch(Exception ex) {
            _logger.LogError(ex, "Falló el pedido {Operation} del canal local de administración.", request.Op);
            return LocalControlResponse.Failure(request.Id, LocalControlErrorCodes.Internal, "Falló el pedido dentro del bot: revisa su log.");
        }
    }

    private async Task WriteAsync(Stream stream, LocalControlResponse response, CancellationToken cancellationToken) {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.ReadTimeout);
        var payload = JsonSerializer.SerializeToUtf8Bytes(response, LocalControlProtocol.Json);
        await stream.WriteAsync(payload, timeout.Token);
        await stream.WriteAsync("\n"u8.ToArray(), timeout.Token);
        await stream.FlushAsync(timeout.Token);
    }
}
