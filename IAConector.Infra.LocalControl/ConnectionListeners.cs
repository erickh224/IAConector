using System.IO.Pipes;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace IAConector.Infra.LocalControl;

internal interface IConnectionListener : IAsyncDisposable {
    Task<Stream> AcceptAsync(CancellationToken cancellationToken);
}

[SupportedOSPlatform("windows")]
internal sealed class NamedPipeListener : IConnectionListener {

    private readonly string _name;
    private readonly int _maxInstances;
    private readonly PipeSecurity _security;
    private NamedPipeServerStream? _pending;

    public NamedPipeListener(string name, int maxConnections) {
        _name = name;
        _maxInstances = maxConnections + 1;
        _security = CurrentUserOnly();
        _pending = Create(PipeOptions.FirstPipeInstance);
    }

    public async Task<Stream> AcceptAsync(CancellationToken cancellationToken) {
        var pipe = _pending ??= Create(PipeOptions.None);
        try {
            await pipe.WaitForConnectionAsync(cancellationToken);
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            throw;
        } catch {
            _pending = TryCreate();
            await pipe.DisposeAsync();
            throw;
        }

        _pending = TryCreate();
        return pipe;
    }

    public ValueTask DisposeAsync() {
        return _pending?.DisposeAsync() ?? ValueTask.CompletedTask;
    }

    internal static PipeSecurity CurrentUserOnly() {
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User!;
        var security = new PipeSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(user);
        security.AddAccessRule(new PipeAccessRule(user, PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return security;
    }

    private NamedPipeServerStream? TryCreate() {
        try {
            return Create(PipeOptions.None);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    private NamedPipeServerStream Create(PipeOptions extra) {
        return NamedPipeServerStreamAcl.Create(_name, PipeDirection.InOut, _maxInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | extra, 0, 0, _security);
    }
}

[UnsupportedOSPlatform("windows")]
internal sealed class UnixSocketListener : IConnectionListener {

    private const UnixFileMode _ownerOnlyDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode _ownerOnlySocket = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly string _path;
    private readonly Socket _socket;

    public UnixSocketListener(string path, int backlog) {
        if(Encoding.UTF8.GetByteCount(path) > LocalControlEndpoint.MaxSocketPathBytes) {
            throw new IOException($"La ruta del socket local es demasiado larga para el sistema ({path}). Usa una carpeta de datos más corta en Database:Path.");
        }

        _path = path;
        var directory = Path.GetDirectoryName(path)!;
        if(Directory.Exists(directory)) {
            File.SetUnixFileMode(directory, _ownerOnlyDirectory);
        } else {
            Directory.CreateDirectory(directory, _ownerOnlyDirectory);
        }

        File.Delete(path);
        _socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try {
            _socket.Bind(new UnixDomainSocketEndPoint(path));
            File.SetUnixFileMode(path, _ownerOnlySocket);
            _socket.Listen(backlog);
        } catch {
            _socket.Dispose();
            throw;
        }
    }

    public async Task<Stream> AcceptAsync(CancellationToken cancellationToken) {
        var client = await _socket.AcceptAsync(cancellationToken);
        return new NetworkStream(client, ownsSocket: true);
    }

    public ValueTask DisposeAsync() {
        _socket.Dispose();
        try {
            File.Delete(_path);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
        }

        return ValueTask.CompletedTask;
    }
}
