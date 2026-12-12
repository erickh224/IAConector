using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Domain.Tools;
using Moq;

namespace IAConector.Tests.Modules.LocalAdmin;

public class LocalAdminRequestHandlerTests : IDisposable {

    private readonly LocalAdminTestHost _host = new();

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task Ping_and_status_answer_without_a_PIN() {
        _host.HerdrOptions.Enabled = true;
        _host.HerdrOptions.Controller.Enabled = true;
        _host.HerdrOptions.Controller.Name = "controlador";
        _host.Controller.Active = true;
        _host.Herdr.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new IAConector.Abstractions.Herdr.HerdrAgent("p1", "w1", "t1", "claude", "idle", "", "", false)
        ]);
        await _host.AddPersonAsync("5005", "Ana");
        _host.Health.RecordError(_host.Time.GetUtcNow(), "Falló algo\n   at Stack.Trace()");

        (await _host.SendAsync(LocalControlOperations.Ping)).Ok.Should().BeTrue();
        var status = (await _host.SendAsync(LocalControlOperations.Status)).Status!;

        status.ProcessId.Should().Be(Environment.ProcessId);
        status.PendingRequests.Should().Be(1);
        status.AdminPinConfigured.Should().BeFalse();
        status.Herdr.Should().Be(new HerdrStatusInfo(true, true, 1, null));
        status.Controller.Should().Be(new ControllerStatusInfo(true, "controlador", ControllerStates.Missing));
        status.Telegram.Mode.Should().Be(TelegramModes.Disabled);
        status.LastError!.Summary.Should().Be("Falló algo");
    }

    [Fact]
    public async Task Status_reports_an_unreachable_herdr_without_failing() {
        _host.HerdrOptions.Enabled = true;
        _host.Herdr.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("herdr no está corriendo"));

        var status = (await _host.SendAsync(LocalControlOperations.Status)).Status!;

        status.Herdr.Should().Be(new HerdrStatusInfo(true, false, null, "herdr no está corriendo"));
    }

    [Fact]
    public async Task Admin_operations_are_refused_until_a_PIN_exists() {
        var response = await _host.SendAsync(LocalControlOperations.PeopleList);

        response.Error!.Code.Should().Be(LocalControlErrorCodes.PinNotSet);
        (await _host.SendAsync(LocalControlOperations.PinVerify, pin: "1234")).Error!.Code.Should().Be(LocalControlErrorCodes.PinNotSet);
        (await _host.SendAsync(LocalControlOperations.PinStatus)).Pin.Should().Be(new PinStateInfo(false, null));
    }

    [Fact]
    public async Task Setting_the_PIN_opens_a_session_that_authorizes_admin_operations() {
        var set = await _host.SendAsync(LocalControlOperations.PinSet, pin: "2468");

        set.Ok.Should().BeTrue();
        set.Session!.IdleMinutes.Should().Be(15);
        (await _host.SendAsync(LocalControlOperations.PeopleList, token: set.Session.Token)).Ok.Should().BeTrue();
        (await _host.SendAsync(LocalControlOperations.PinSet, pin: "1357")).Error!.Code.Should().Be(LocalControlErrorCodes.PinAlreadySet);
        (await _host.SendAsync(LocalControlOperations.PinSet, pin: "12")).Error!.Code.Should().Be(LocalControlErrorCodes.PinAlreadySet);
    }

    [Fact]
    public async Task A_bad_PIN_format_is_refused_when_setting_it() {
        var response = await _host.SendAsync(LocalControlOperations.PinSet, pin: "12ab");

        response.Error!.Code.Should().Be(LocalControlErrorCodes.PinInvalid);
        _host.Pin.State().Configured.Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public async Task Without_a_valid_token_admin_operations_are_unauthorized(string? token) {
        _host.Pin.Set("2468");
        var id = await _host.AddPersonAsync("5005", "Ana");

        foreach(var op in new[] { LocalControlOperations.PeopleList, LocalControlOperations.PeoplePending, LocalControlOperations.AccessApprove, LocalControlOperations.AccessRole, LocalControlOperations.AccessBlock, LocalControlOperations.AccessUnblock }) {
            var response = await _host.SendAsync(op, token: token, personId: id, role: ChatRoles.Reader);
            response.Error!.Code.Should().Be(LocalControlErrorCodes.Unauthorized, op);
            response.People.Should().BeNull();
        }

        (await _host.SendAsync(LocalControlOperations.PeoplePending, token: await _host.LoginAsync())).People.Should().ContainSingle();
    }

    [Fact]
    public async Task An_idle_session_expires() {
        var token = await _host.LoginAsync();
        _host.Time.Advance(TimeSpan.FromMinutes(16));

        (await _host.SendAsync(LocalControlOperations.PeopleList, token: token)).Error!.Code.Should().Be(LocalControlErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Ending_a_session_logs_it_out() {
        var token = await _host.LoginAsync();

        (await _host.SendAsync(LocalControlOperations.SessionEnd, token: token)).Ok.Should().BeTrue();

        (await _host.SendAsync(LocalControlOperations.PeopleList, token: token)).Error!.Code.Should().Be(LocalControlErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task A_wrong_PIN_says_how_many_attempts_are_left_and_then_locks() {
        _host.Pin.Set("2468");

        var wrong = await _host.SendAsync(LocalControlOperations.PinVerify, pin: "1111");
        for(var i = 0; i < AdminPinFile.FailuresBeforeLockout - 2; i++) {
            await _host.SendAsync(LocalControlOperations.PinVerify, pin: "1111");
        }

        var locked = await _host.SendAsync(LocalControlOperations.PinVerify, pin: "1111");
        var evenTheRightOne = await _host.SendAsync(LocalControlOperations.PinVerify, pin: "2468");

        wrong.Error!.Code.Should().Be(LocalControlErrorCodes.PinWrong);
        wrong.Error.AttemptsLeft.Should().Be(4);
        wrong.Session.Should().BeNull();
        locked.Error!.Code.Should().Be(LocalControlErrorCodes.PinLocked);
        locked.Error.RetryAfterSeconds.Should().Be(60);
        evenTheRightOne.Error!.Code.Should().Be(LocalControlErrorCodes.PinLocked);
        (await _host.SendAsync(LocalControlOperations.PinStatus)).Pin!.LockedUntil.Should().NotBeNull();
    }

    [Fact]
    public async Task Changing_the_PIN_closes_the_sessions_opened_with_the_old_one() {
        var old = await _host.LoginAsync("2468");

        var wrong = await _host.SendAsync(LocalControlOperations.PinChange, pin: "0000", newPin: "1357");
        var invalid = await _host.SendAsync(LocalControlOperations.PinChange, pin: "2468", newPin: "13");
        var changed = await _host.SendAsync(LocalControlOperations.PinChange, pin: "2468", newPin: "1357");

        wrong.Error!.Code.Should().Be(LocalControlErrorCodes.PinWrong);
        invalid.Error!.Code.Should().Be(LocalControlErrorCodes.PinInvalid);
        changed.Ok.Should().BeTrue();
        (await _host.SendAsync(LocalControlOperations.PeopleList, token: old)).Error!.Code.Should().Be(LocalControlErrorCodes.Unauthorized);
        (await _host.SendAsync(LocalControlOperations.PeopleList, token: changed.Session!.Token)).Ok.Should().BeTrue();
    }

    [Fact]
    public async Task A_PIN_reset_from_the_terminal_closes_every_session() {
        var token = await _host.LoginAsync();

        new AdminPinFile(_host.Pin.FilePath, _host.Time).Reset();

        (await _host.SendAsync(LocalControlOperations.PeopleList, token: token)).Error!.Code.Should().Be(LocalControlErrorCodes.PinNotSet);
        _host.Pin.Set("2468");
        (await _host.SendAsync(LocalControlOperations.PeopleList, token: token)).Error!.Code.Should().Be(LocalControlErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task The_local_admin_approves_with_reader_by_default_and_owners_hear_about_it() {
        var token = await _host.LoginAsync();
        var ana = await _host.AddPersonAsync("5005", "Ana");

        var response = await _host.SendAsync(LocalControlOperations.AccessApprove, token: token, personId: ana);

        response.Ok.Should().BeTrue();
        response.Person!.Role.Should().Be(ChatRoles.Reader);
        response.Person.State.Should().Be("active");
        _host.Outbound.Sent.Should().Contain(x => x.ConversationId == LocalAdminTestHost.OwnerId && x.Text.Contains("Desde el PC"));
    }

    [Fact]
    public async Task Configured_owners_cannot_be_changed_from_the_PC() {
        var token = await _host.LoginAsync();
        var owner = await _host.AddOwnerAsync();

        var people = await _host.SendAsync(LocalControlOperations.PeopleList, token: token);
        var block = await _host.SendAsync(LocalControlOperations.AccessBlock, token: token, personId: owner);
        var role = await _host.SendAsync(LocalControlOperations.AccessRole, token: token, personId: owner, role: ChatRoles.Reader);

        people.People!.Single().IsOwner.Should().BeTrue();
        block.Error!.Code.Should().Be(LocalControlErrorCodes.Protected);
        role.Error!.Code.Should().Be(LocalControlErrorCodes.Protected);
        _host.Outbound.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Admin_errors_name_the_problem() {
        var token = await _host.LoginAsync();
        var ana = await _host.AddPersonAsync("5005", "Ana");

        (await _host.SendAsync(LocalControlOperations.AccessBlock, token: token)).Error!.Code.Should().Be(LocalControlErrorCodes.BadRequest);
        (await _host.SendAsync(LocalControlOperations.AccessBlock, token: token, personId: Guid.NewGuid())).Error!.Code.Should().Be(LocalControlErrorCodes.NotFound);
        (await _host.SendAsync(LocalControlOperations.AccessApprove, token: token, personId: ana, role: ChatRoles.Owner)).Error!.Code.Should().Be(LocalControlErrorCodes.InvalidRole);
        (await _host.SendAsync(LocalControlOperations.AccessRole, token: token, personId: ana, role: ChatRoles.Operator)).Error!.Code.Should().Be(LocalControlErrorCodes.InvalidState);
        (await _host.SendAsync(LocalControlOperations.AccessUnblock, token: token, personId: ana)).Error!.Code.Should().Be(LocalControlErrorCodes.InvalidState);
        (await _host.SendAsync(LocalControlOperations.AccessBlock, token: token, personId: ana)).Ok.Should().BeTrue();
        (await _host.SendAsync(LocalControlOperations.AccessBlock, token: token, personId: ana)).Error!.Code.Should().Be(LocalControlErrorCodes.Unchanged);
    }

    [Fact]
    public async Task Unknown_operations_and_versions_get_an_error() {
        (await _host.SendAsync("drop.tables")).Error!.Code.Should().Be(LocalControlErrorCodes.UnknownOperation);
        (await _host.SendAsync("")).Error!.Code.Should().Be(LocalControlErrorCodes.BadRequest);
        (await _host.Handler.HandleAsync(new LocalControlRequest { V = 2, Id = "x", Op = LocalControlOperations.Ping })).Error!.Code.Should().Be(LocalControlErrorCodes.UnsupportedVersion);
    }
}
