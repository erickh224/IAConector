using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Desktop.Services;
using IAConector.Infra.LocalControl;
using IAConector.Tests.Modules.LocalAdmin;
using Microsoft.Extensions.Logging.Abstractions;

namespace IAConector.Tests.Desktop;

public sealed class DesktopChannelIntegrationTests : IAsyncLifetime {

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "iaconector-tests", Guid.NewGuid().ToString("N"));
    private readonly CancellationTokenSource _stop = new();
    private readonly LocalAdminTestHost _host = new();
    private Task _server = Task.CompletedTask;
    private LocalControlEndpoint _endpoint = null!;

    public async Task InitializeAsync() {
        _endpoint = LocalControlEndpoint.Resolve(_directory, null);
        var server = new LocalControlServer(_endpoint, _host.Handler, new LocalControlServerOptions(), NullLogger.Instance);
        _server = server.RunAsync(_stop.Token);
        await server.Listening.WaitAsync(TimeSpan.FromSeconds(10));
    }

    public async Task DisposeAsync() {
        await _stop.CancelAsync();
        await _server;
        _stop.Dispose();
        _host.Dispose();
        if(Directory.Exists(_directory)) {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task The_desktop_channel_runs_the_whole_admin_flow_against_a_real_local_server() {
        var ana = await _host.AddPersonAsync("5005", "Ana");
        await _host.AddOwnerAsync();
        var channel = new LocalControlBotChannel(_endpoint);

        var status = await channel.GetStatusAsync();
        var noPin = await channel.GetPinStateAsync();
        var refused = await channel.ListPeopleAsync("token-inventado");
        var created = await channel.CreatePinAsync("2468");
        await channel.EndSessionAsync(created.Value!.Token);
        var wrong = await channel.UnlockAsync("1111");
        var session = await channel.UnlockAsync("2468");
        var people = await channel.ListPeopleAsync(session.Value!.Token);
        var approved = await channel.ChangeAccessAsync(session.Value.Token, AccessAction.Approve, ana, "reader");
        var again = await channel.ChangeAccessAsync(session.Value.Token, AccessAction.Approve, ana, "reader");
        var owner = people.Value!.Single(p => p.IsOwner);
        var protectedOwner = await channel.ChangeAccessAsync(session.Value.Token, AccessAction.Block, owner.Id, null);

        status.Value!.PendingRequests.Should().Be(1);
        noPin.Value!.Configured.Should().BeFalse();
        refused.Error!.Code.Should().Be(LocalControlErrorCodes.PinNotSet);
        wrong.Error!.Code.Should().Be(LocalControlErrorCodes.PinWrong);
        wrong.Error.Message.Should().Contain("PIN");
        people.Value.Should().Contain(p => p.Name == "Ana" && p.State == "pending");
        approved.Value!.Role.Should().Be("reader");
        again.Error!.Code.Should().Be(LocalControlErrorCodes.InvalidState);
        protectedOwner.Error!.Code.Should().Be(LocalControlErrorCodes.Protected);
        _host.Outbound.Sent.Should().Contain(x => x.Text.Contains("Desde el PC"));
    }

    [Fact]
    public async Task A_bot_that_is_not_running_is_reported_as_unavailable() {
        var channel = new LocalControlBotChannel(LocalControlEndpoint.Resolve(Path.Combine(_directory, "nadie"), null));

        var status = await channel.GetStatusAsync();

        status.BotUnavailable.Should().BeTrue();
        status.Error!.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task A_connection_that_breaks_mid_request_is_reported_instead_of_thrown() {
        // On Unix sockets a bot that dies mid-request surfaces as an IOException (connection reset) from the read.
        var channel = new LocalControlBotChannel(_endpoint, (_, _, _) => throw new IOException("Connection reset by peer"));

        var status = await channel.GetStatusAsync();
        var people = await channel.ListPeopleAsync("tok");
        var ending = () => channel.EndSessionAsync("tok");

        status.Error!.Code.Should().Be(ChannelErrorCodes.ChannelBroken);
        status.Error.Message.Should().StartWith("La conversación con el bot se cortó");
        people.Error!.Code.Should().Be(ChannelErrorCodes.ChannelBroken);
        await ending.Should().NotThrowAsync();
    }
}