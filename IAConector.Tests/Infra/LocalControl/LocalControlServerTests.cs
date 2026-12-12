using System.IO.Pipes;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Infra.LocalControl;
using IAConector.Tests.Modules.LocalAdmin;
using Microsoft.Extensions.Logging.Abstractions;

namespace IAConector.Tests.Infra.LocalControl;

public class LocalControlServerTests : IAsyncLifetime {

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "iaconector-tests", Guid.NewGuid().ToString("N"));
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Task> _servers = [];

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() {
        await _stop.CancelAsync();
        await Task.WhenAll(_servers);
        _stop.Dispose();
        if(Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task The_whole_admin_flow_works_over_a_real_local_connection() {
        using var host = new LocalAdminTestHost();
        var ana = await host.AddPersonAsync("5005", "Ana");
        var endpoint = await StartAsync(host.Handler);
        await using var client = await LocalControlClient.ConnectAsync(endpoint);

        var ping = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.Ping });
        var status = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.Status });
        var refused = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PeopleList });
        var set = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PinSet, Pin = "2468" });
        var pending = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.PeoplePending, Token = set.Session!.Token });
        var approved = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.AccessApprove, Token = set.Session.Token, PersonId = ana, Role = "operator" });

        ping.Ok.Should().BeTrue();
        ping.Id.Should().NotBeNullOrEmpty();
        status.Status!.PendingRequests.Should().Be(1);
        refused.Error!.Code.Should().Be(LocalControlErrorCodes.PinNotSet);
        pending.People!.Single().Name.Should().Be("Ana");
        approved.Person!.Role.Should().Be("operator");
        host.Outbound.Sent.Should().Contain(x => x.Text.Contains("Desde el PC"));
    }

    [Fact]
    public async Task Malformed_requests_get_an_error_and_the_connection_keeps_working() {
        var endpoint = await StartAsync(new EchoHandler());
        await using var raw = await RawAsync(endpoint);

        (await ExchangeAsync(raw, "esto no es json")).Should().Contain("\"code\":\"bad_request\"");
        (await ExchangeAsync(raw, "[1,2,3]")).Should().Contain("\"code\":\"bad_request\"");
        (await ExchangeAsync(raw, "{\"op\":\"ping\"}")).Should().Contain("\"code\":\"bad_request\"", "the version is required");
        (await ExchangeAsync(raw, "{\"v\":1,\"op\":\"ping\",\"person_id\":\"no-es-guid\"}")).Should().Contain("\"code\":\"bad_request\"");
        (await ExchangeAsync(raw, "null")).Should().Contain("\"code\":\"bad_request\"");
        (await ExchangeAsync(raw, "{\"v\":1,\"id\":\"7\",\"op\":\"ping\",\"extra\":true}")).Should().Contain("\"id\":\"7\"").And.Contain("\"ok\":true");
    }

    [Fact]
    public async Task Invalid_UTF8_is_a_bad_request_not_a_crash() {
        var endpoint = await StartAsync(new EchoHandler());
        await using var raw = await RawAsync(endpoint);
        await raw.WriteAsync(new byte[] { (byte)'{', (byte)'"', 0xC3, 0x28, (byte)'"', (byte)':', (byte)'1', (byte)'}', (byte)'\n' });

        (await ReadLineAsync(raw)).Should().Contain("\"code\":\"bad_request\"");
    }

    [Fact]
    public async Task A_request_over_the_size_limit_is_refused_and_the_connection_closed() {
        var endpoint = await StartAsync(new EchoHandler());
        await using var raw = await RawAsync(endpoint);
        var huge = "{\"v\":1,\"op\":\"ping\",\"pin\":\"" + new string('1', LocalControlProtocol.MaxRequestBytes) + "\"}";

        (await ExchangeAsync(raw, huge)).Should().Contain("\"code\":\"too_large\"");
        (await ReadLineAsync(raw)).Should().BeNull();
    }

    [Fact]
    public async Task An_idle_connection_is_closed() {
        var endpoint = await StartAsync(new EchoHandler(), new LocalControlServerOptions { IdleTimeout = TimeSpan.FromMilliseconds(200) });
        await using var raw = await RawAsync(endpoint);

        (await ReadLineAsync(raw)).Should().BeNull();
    }

    [Fact]
    public async Task A_failing_handler_answers_internal_and_the_server_keeps_running() {
        var endpoint = await StartAsync(new ThrowingHandler());
        await using var client = await LocalControlClient.ConnectAsync(endpoint);

        var first = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.Ping });
        var second = await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.Ping });

        first.Error!.Code.Should().Be(LocalControlErrorCodes.Internal);
        first.Error.Message.Should().NotContain("secreto");
        second.Error!.Code.Should().Be(LocalControlErrorCodes.Internal);
    }

    [Fact]
    public async Task Connections_beyond_the_limit_wait_for_a_free_slot() {
        var endpoint = await StartAsync(new EchoHandler(), new LocalControlServerOptions { MaxConnections = 1 });
        var first = await LocalControlClient.ConnectAsync(endpoint);
        (await first.SendAsync(new LocalControlRequest { Op = LocalControlOperations.Ping })).Ok.Should().BeTrue();

        var second = Task.Run(async () => {
            await using var client = await LocalControlClient.ConnectAsync(endpoint, TimeSpan.FromSeconds(10));
            return await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.Ping });
        });
        await Task.Delay(300);
        second.IsCompleted.Should().BeFalse();

        await first.DisposeAsync();

        (await second.WaitAsync(TimeSpan.FromSeconds(10))).Ok.Should().BeTrue();
    }

    [Fact]
    public async Task Without_the_bot_the_client_says_it_is_unavailable() {
        var endpoint = LocalControlEndpoint.Resolve(_directory, null);

        var act = () => LocalControlClient.ConnectAsync(endpoint, TimeSpan.FromMilliseconds(300));

        await act.Should().ThrowAsync<LocalControlUnavailableException>();
    }

    [Fact]
    public async Task The_channel_is_a_pipe_or_unix_socket_and_never_a_tcp_listener() {
        var before = TcpListeners();
        var endpoint = await StartAsync(new EchoHandler());
        await using(var client = await LocalControlClient.ConnectAsync(endpoint)) {
            (await client.SendAsync(new LocalControlRequest { Op = LocalControlOperations.Ping })).Ok.Should().BeTrue();
        }

        var whileRunning = TcpListeners().Except(before).ToList();
        await _stop.CancelAsync();
        await Task.WhenAll(_servers);
        var opened = whileRunning.Except(TcpListeners().Except(before)).ToList();

        opened.Should().BeEmpty("no TCP port may appear while the channel runs and go away when it stops");
        if(OperatingSystem.IsWindows()) {
            endpoint.UsesNamedPipe.Should().BeTrue();
        } else {
            endpoint.SocketPath.Should().StartWith(_directory);
        }
    }

    [Fact]
    public async Task On_Windows_the_pipe_only_lets_in_the_current_user_and_never_the_network() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        var security = NamedPipeListener.CurrentUserOnly();
        var rules = security.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier)).Cast<PipeAccessRule>().ToList();
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();

        security.AreAccessRulesProtected.Should().BeTrue();
        rules.Where(r => r.AccessControlType == System.Security.AccessControl.AccessControlType.Allow).Select(r => r.IdentityReference).Should().Equal(identity.User);
        rules.Should().Contain(r => r.AccessControlType == System.Security.AccessControl.AccessControlType.Deny
            && r.IdentityReference == new System.Security.Principal.SecurityIdentifier(System.Security.Principal.WellKnownSidType.NetworkSid, null));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task On_Unix_the_socket_and_its_folder_are_private() {
        if(OperatingSystem.IsWindows()) {
            return;
        }

        var endpoint = await StartAsync(new EchoHandler());

        File.GetUnixFileMode(endpoint.SocketPath!).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.GetUnixFileMode(Path.GetDirectoryName(endpoint.SocketPath!)!).Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Fact]
    public async Task A_second_server_cannot_take_over_a_name_already_in_use() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        var endpoint = await StartAsync(new EchoHandler());
        var intruder = new LocalControlServer(endpoint, new EchoHandler(), new LocalControlServerOptions(), NullLogger.Instance);

        var act = () => intruder.RunAsync(_stop.Token);

        await act.Should().ThrowAsync<Exception>();
        intruder.Listening.IsFaulted.Should().BeTrue();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public async Task The_pipe_name_is_never_left_free_for_another_process_between_connections(int maxConnections) {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        var endpoint = LocalControlEndpoint.Resolve(_directory, null);
        await using var listener = new NamedPipeListener(endpoint.Name, maxConnections);
        for(var i = 0; i < 3; i++) {
            await using var client = new NamedPipeClientStream(".", endpoint.Name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var accepted = listener.AcceptAsync(CancellationToken.None);
            await client.ConnectAsync(5_000);
            await (await accepted).DisposeAsync();

            // A squatter would create the first instance of a free name and then receive our clients or join our server.
            var squat = () => NamedPipeServerStreamAcl.Create(endpoint.Name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.FirstPipeInstance, 0, 0, null).Dispose();
            squat.Should().Throw<Exception>();
        }
    }

    private async Task<LocalControlEndpoint> StartAsync(ILocalControlHandler handler, LocalControlServerOptions? options = null) {
        var endpoint = LocalControlEndpoint.Resolve(_directory, null);
        var server = new LocalControlServer(endpoint, handler, options ?? new LocalControlServerOptions(), NullLogger.Instance);
        _servers.Add(server.RunAsync(_stop.Token));
        await server.Listening.WaitAsync(TimeSpan.FromSeconds(10));
        return endpoint;
    }

    private static async Task<Stream> RawAsync(LocalControlEndpoint endpoint) {
        if(OperatingSystem.IsWindows()) {
            var pipe = new NamedPipeClientStream(".", endpoint.Name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await pipe.ConnectAsync(5_000);
            return pipe;
        }

        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await socket.ConnectAsync(new UnixDomainSocketEndPoint(endpoint.SocketPath!));
        return new NetworkStream(socket, ownsSocket: true);
    }

    private static async Task<string?> ExchangeAsync(Stream stream, string line) {
        await stream.WriteAsync(Encoding.UTF8.GetBytes(line + "\n"));
        await stream.FlushAsync();
        return await ReadLineAsync(stream);
    }

    private static async Task<string?> ReadLineAsync(Stream stream) {
        var reader = new LineReader(stream, LocalControlProtocol.MaxResponseBytes);
        var result = await reader.ReadAsync(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), CancellationToken.None);
        return result.Status == LineStatus.Line ? Encoding.UTF8.GetString(result.Line!) : null;
    }

    private static HashSet<IPEndPoint> TcpListeners() {
        return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().ToHashSet();
    }

    private sealed class EchoHandler : ILocalControlHandler {
        public Task<LocalControlResponse> HandleAsync(LocalControlRequest request, CancellationToken cancellationToken = default) {
            return Task.FromResult(LocalControlResponse.Success(request.Id));
        }
    }

    private sealed class ThrowingHandler : ILocalControlHandler {
        public Task<LocalControlResponse> HandleAsync(LocalControlRequest request, CancellationToken cancellationToken = default) {
            throw new InvalidOperationException("detalle secreto");
        }
    }
}
