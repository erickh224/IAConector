using System.Globalization;
using System.IO.Pipes;
using System.Net.Sockets;
using System.Text.Json;
using IAConector.Abstractions.LocalControl;

namespace IAConector.Infra.LocalControl;

public sealed class LocalControlClient : IAsyncDisposable {

    public static readonly TimeSpan DefaultConnectTimeout = TimeSpan.FromSeconds(3);

    public static readonly TimeSpan DefaultResponseTimeout = TimeSpan.FromSeconds(30);

    private readonly Stream _stream;
    private readonly LineReader _reader;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _nextId;

    private LocalControlClient(Stream stream) {
        _stream = stream;
        _reader = new LineReader(stream, LocalControlProtocol.MaxResponseBytes);
    }

    public TimeSpan ResponseTimeout { get; init; } = DefaultResponseTimeout;

    public static async Task<LocalControlClient> ConnectAsync(LocalControlEndpoint endpoint, TimeSpan? timeout = null, CancellationToken cancellationToken = default) {
        var wait = timeout ?? DefaultConnectTimeout;
        return new LocalControlClient(OperatingSystem.IsWindows()
            ? await ConnectPipeAsync(endpoint, wait, cancellationToken)
            : await ConnectSocketAsync(endpoint, wait, cancellationToken));
    }

    public async Task<LocalControlResponse> SendAsync(LocalControlRequest request, CancellationToken cancellationToken = default) {
        await _gate.WaitAsync(cancellationToken);
        try {
            var outgoing = request.Id == null ? request with { Id = Interlocked.Increment(ref _nextId).ToString(CultureInfo.InvariantCulture) } : request;
            var payload = JsonSerializer.SerializeToUtf8Bytes(outgoing, LocalControlProtocol.Json);
            if(payload.Length > LocalControlProtocol.MaxRequestBytes) {
                throw new LocalControlProtocolException($"El pedido supera el máximo de {LocalControlProtocol.MaxRequestBytes / 1024} KB.");
            }

            try {
                await _stream.WriteAsync(payload, cancellationToken);
                await _stream.WriteAsync("\n"u8.ToArray(), cancellationToken);
                await _stream.FlushAsync(cancellationToken);
            } catch(IOException ex) {
                throw new LocalControlProtocolException("El bot cerró la conexión.", ex);
            }

            var line = await _reader.ReadAsync(ResponseTimeout, ResponseTimeout, cancellationToken);
            return line.Status switch {
                LineStatus.Line => Parse(line.Line!, outgoing.Id),
                LineStatus.TimedOut => throw new LocalControlProtocolException($"El bot no respondió en {ResponseTimeout.TotalSeconds:0} s."),
                LineStatus.TooLarge => throw new LocalControlProtocolException("La respuesta del bot es demasiado grande."),
                _ => throw new LocalControlProtocolException("El bot cerró la conexión sin responder.")
            };
        } finally {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync() {
        await _stream.DisposeAsync();
        _gate.Dispose();
    }

    private static LocalControlResponse Parse(byte[] line, string? expectedId) {
        LocalControlResponse? response;
        try {
            response = JsonSerializer.Deserialize<LocalControlResponse>(line, LocalControlProtocol.Json);
        } catch(JsonException ex) {
            throw new LocalControlProtocolException("El bot respondió algo que no es JSON válido.", ex);
        }

        if(response == null) {
            throw new LocalControlProtocolException("El bot respondió vacío.");
        }

        if(response.Id != null && !string.Equals(response.Id, expectedId, StringComparison.Ordinal)) {
            throw new LocalControlProtocolException("La respuesta del bot no corresponde al pedido.");
        }

        return response;
    }

    private static async Task<Stream> ConnectPipeAsync(LocalControlEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken) {
        var pipe = new NamedPipeClientStream(".", endpoint.Name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try {
            await pipe.ConnectAsync(timeout, cancellationToken);
            return pipe;
        } catch(TimeoutException ex) {
            await pipe.DisposeAsync();
            throw new LocalControlUnavailableException($"El bot no respondió en {endpoint.Address}: ¿está corriendo?", ex);
        } catch(UnauthorizedAccessException ex) {
            await pipe.DisposeAsync();
            throw new LocalControlUnavailableException($"{endpoint.Address} pertenece a otro usuario: no me conecto.", ex);
        } catch(IOException ex) {
            await pipe.DisposeAsync();
            throw new LocalControlUnavailableException($"No pude conectarme a {endpoint.Address}: {ex.Message}", ex);
        } catch {
            await pipe.DisposeAsync();
            throw;
        }
    }

    private static async Task<Stream> ConnectSocketAsync(LocalControlEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken) {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(timeout);
        try {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpoint.SocketPath!), deadline.Token);
            return new NetworkStream(socket, ownsSocket: true);
        } catch(Exception ex) when(ex is SocketException or OperationCanceledException && !cancellationToken.IsCancellationRequested) {
            socket.Dispose();
            throw new LocalControlUnavailableException($"El bot no respondió en {endpoint.Address}: ¿está corriendo?", ex);
        } catch {
            socket.Dispose();
            throw;
        }
    }
}
