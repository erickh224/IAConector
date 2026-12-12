using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Abstractions.Pairing;
using IAConector.Tests.Modules.LocalAdmin;

namespace IAConector.Tests.Modules.Pairing;

public sealed class PairingAuthorizationTests : IDisposable {

    private readonly LocalAdminTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task On_a_first_install_without_PIN_or_owners_pairing_needs_no_session() {
        _host.AccessOptions.Owners.Clear();

        var started = await _host.SendAsync(LocalControlOperations.PairingStart, kind: PairingKinds.Owner);

        started.Ok.Should().BeTrue();
        var status = await _host.SendAsync(LocalControlOperations.PairingStatus, pairingId: started.Pairing!.Id);
        status.Pairing!.State.Should().Be(PairingStates.Waiting);
        (await _host.SendAsync(LocalControlOperations.PairingCancel, pairingId: started.Pairing.Id)).Pairing!.State.Should().Be(PairingStates.Cancelled);
    }

    [Fact]
    public async Task Without_PIN_a_first_install_cannot_start_another_pairing_once_an_owner_was_paired() {
        _host.AccessOptions.Owners.Clear();
        var owner = (await _host.SendAsync(LocalControlOperations.PairingStart, kind: PairingKinds.Owner)).Pairing!;
        var code = owner.Link![(owner.Link.IndexOf('=') + 1)..];
        await _host.Pairing.HandleAsync(new TelegramStartCommand(777, TelegramChatTypes.Private, null, 777, "Ana", null, null, code));

        var status = await _host.SendAsync(LocalControlOperations.PairingStatus, pairingId: owner.Id);
        var another = await _host.SendAsync(LocalControlOperations.PairingStart, kind: PairingKinds.Owner);
        var group = await _host.SendAsync(LocalControlOperations.PairingStart, kind: PairingKinds.Group);

        status.Pairing!.State.Should().Be(PairingStates.Done);
        another.Error!.Code.Should().Be(LocalControlErrorCodes.PinNotSet);
        group.Error!.Code.Should().Be(LocalControlErrorCodes.PinNotSet);
        var token = await _host.LoginAsync();
        (await _host.SendAsync(LocalControlOperations.PairingStart, token: token, kind: PairingKinds.Group)).Ok.Should().BeTrue();
    }

    [Fact]
    public async Task Once_the_bot_has_owners_pairing_asks_for_a_PIN_first() {
        var response = await _host.SendAsync(LocalControlOperations.PairingStart, kind: PairingKinds.Owner);

        response.Error!.Code.Should().Be(LocalControlErrorCodes.PinNotSet);
        _host.Pairing.ActiveCount.Should().Be(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-token")]
    public async Task With_a_PIN_every_pairing_operation_needs_a_valid_session(string? token) {
        _host.AccessOptions.Owners.Clear();
        _host.Pin.Set("2468");

        (await _host.SendAsync(LocalControlOperations.PairingStart, token: token, kind: PairingKinds.Owner)).Error!.Code.Should().Be(LocalControlErrorCodes.Unauthorized);
        (await _host.SendAsync(LocalControlOperations.PairingStatus, token: token, pairingId: "x")).Error!.Code.Should().Be(LocalControlErrorCodes.Unauthorized);
        (await _host.SendAsync(LocalControlOperations.PairingCancel, token: token, pairingId: "x")).Error!.Code.Should().Be(LocalControlErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task With_a_session_pairing_works_and_reports_bad_requests() {
        var token = await _host.LoginAsync();

        (await _host.SendAsync(LocalControlOperations.PairingStart, token: token, kind: PairingKinds.Group)).Pairing!.Kind.Should().Be(PairingKinds.Group);
        (await _host.SendAsync(LocalControlOperations.PairingStart, token: token, kind: "channel")).Error!.Code.Should().Be(LocalControlErrorCodes.BadRequest);
        (await _host.SendAsync(LocalControlOperations.PairingStatus, token: token, pairingId: "nope")).Error!.Code.Should().Be(LocalControlErrorCodes.NotFound);
    }

    [Fact]
    public async Task Without_telegram_the_bot_says_pairing_is_unavailable() {
        var token = await _host.LoginAsync();
        _host.PairingApi.IsAvailable = false;

        var response = await _host.SendAsync(LocalControlOperations.PairingStart, token: token, kind: PairingKinds.Owner);

        response.Error!.Code.Should().Be(LocalControlErrorCodes.PairingUnavailable);
    }
}
