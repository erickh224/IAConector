using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Desktop.Features.People;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class PinAndPeopleViewModelTests {

    private static readonly Guid _anaId = Guid.NewGuid();
    private static readonly Guid _ownerId = Guid.NewGuid();
    private static readonly Guid _luisId = Guid.NewGuid();

    private readonly FakeBotChannel _channel = new();
    private readonly ManualTimeProvider _time = new();
    private readonly ManualTicker _ticker = new();
    private readonly AdminSessionStore _session;
    private readonly PinViewModel _pin;
    private readonly PeopleViewModel _people;

    public PinAndPeopleViewModelTests() {
        _session = new AdminSessionStore(_time);
        _pin = new PinViewModel(_channel, _session, _time, _ticker);
        _people = new PeopleViewModel(_channel, _session, _pin, _ticker);
        _channel.People = [
            new AccessPersonInfo(_ownerId, "Erick", "erick", "Telegram", "1001", "owner", "active", null, true),
            new AccessPersonInfo(_anaId, "Ana", "anap", "Telegram", "5005", null, "pending", null, false),
            new AccessPersonInfo(_luisId, "Luis", null, "Telegram", "6006", "reader", "blocked", null, false)
        ];
    }

    private async Task UnlockAsync() {
        await _people.ActivateAsync();
        _pin.Pin = "2468";
        await _pin.UnlockCommand.ExecuteAsync(null);
        await Task.Yield();
    }

    [Fact]
    public async Task Unlocking_keeps_only_the_session_token_and_lists_the_people() {
        string? sentPin = null;
        _channel.OnUnlock = pin => {
            sentPin = pin;
            return ChannelResult<AdminSessionInfo>.Success(FakeBotChannel.Session("tok-1"));
        };

        await UnlockAsync();

        sentPin.Should().Be("2468");
        _pin.Pin.Should().BeEmpty();
        _session.Token.Should().Be("tok-1");
        _people.IsUnlocked.Should().BeTrue();
        _people.People.Select(p => p.Name).Should().Equal("Erick", "Ana", "Luis");
        _channel.TokensUsed.Should().OnlyContain(t => t == "tok-1");
    }

    [Fact]
    public async Task A_wrong_PIN_is_cleared_and_the_bot_message_is_shown() {
        _channel.OnUnlock = _ => ChannelResult<AdminSessionInfo>.Failure(new LocalControlError(LocalControlErrorCodes.PinWrong, "PIN incorrecto. Te quedan 4 intentos.", 4));

        await UnlockAsync();

        _pin.Pin.Should().BeEmpty();
        _pin.Message.Should().Be("PIN incorrecto. Te quedan 4 intentos.");
        _people.IsUnlocked.Should().BeFalse();
        _session.IsOpen.Should().BeFalse();
    }

    [Fact]
    public async Task A_lockout_shows_the_time_left_counts_down_and_blocks_new_attempts() {
        _channel.OnUnlock = _ => ChannelResult<AdminSessionInfo>.Failure(new LocalControlError(LocalControlErrorCodes.PinLocked, "Espera.", RetryAfterSeconds: 120));

        await UnlockAsync();

        _pin.LockoutMessage.Should().Be("Hubo demasiados PIN incorrectos. Espera 2:00 antes de probar de nuevo.");
        _pin.Pin = "1357";
        _pin.UnlockCommand.CanExecute(null).Should().BeFalse();

        _time.Advance(TimeSpan.FromSeconds(75));
        _ticker.Fire(TimeSpan.FromSeconds(1));
        _pin.LockoutMessage.Should().Be("Hubo demasiados PIN incorrectos. Espera 0:45 antes de probar de nuevo.");

        _time.Advance(TimeSpan.FromSeconds(45));
        _ticker.Fire(TimeSpan.FromSeconds(1));
        _pin.IsLockedOut.Should().BeFalse();
        _pin.UnlockCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_lockout_reported_by_pin_status_is_shown_on_open() {
        _channel.Pin = new PinStateInfo(true, _time.GetUtcNow().AddMinutes(4));

        await _people.ActivateAsync();

        _pin.IsUnlocking.Should().BeTrue();
        _pin.LockoutMessage.Should().Be("Hubo demasiados PIN incorrectos. Espera 4:00 antes de probar de nuevo.");
    }

    [Fact]
    public async Task Without_a_PIN_it_asks_to_create_one_and_checks_both_entries() {
        _channel.Pin = new PinStateInfo(false, null);
        await _people.ActivateAsync();

        _pin.IsCreating.Should().BeTrue();
        _pin.Pin = "2468";
        _pin.PinConfirmation = "2469";
        await _pin.CreateCommand.ExecuteAsync(null);
        _pin.Message.Should().Be("Los dos PIN no coinciden: no cambié nada.");
        _channel.Calls.Should().NotContain("pin.set");

        _pin.Pin = "2468";
        _pin.PinConfirmation = "2468";
        await _pin.CreateCommand.ExecuteAsync(null);
        await Task.Yield();

        _pin.Pin.Should().BeEmpty();
        _pin.PinConfirmation.Should().BeEmpty();
        _people.IsUnlocked.Should().BeTrue();
    }

    [Fact]
    public async Task Approving_sends_the_session_token_and_the_role_and_updates_the_row() {
        await UnlockAsync();
        _channel.OnChange = (change, id, role) => ChannelResult<AccessPersonInfo>.Success(_channel.People[1] with { Role = role, State = "active" });
        var ana = _people.People.Single(p => p.Name == "Ana");

        await ana.ApproveAsOperatorCommand.ExecuteAsync(null);

        _channel.Calls.Should().Contain("access.Approve:operator");
        _channel.TokensUsed.Should().OnlyContain(t => t == "tok-1");
        _people.Message.Should().Be("Listo: Ana (@anap) ahora es operador. Los owners reciben un aviso en Telegram.");
        _people.People.Single(p => p.Name == "Ana").State.Should().Be("activo");
    }

    [Fact]
    public async Task Errors_from_the_channel_are_shown_in_Spanish() {
        await UnlockAsync();
        _channel.OnChange = (_, _, _) => ChannelResult<AccessPersonInfo>.Failure(new LocalControlError(LocalControlErrorCodes.InvalidState, "Solo se aprueba a alguien pendiente."));

        await _people.People.Single(p => p.Name == "Luis").UnblockCommand.ExecuteAsync(null);

        _people.MessageFailed.Should().BeTrue();
        _people.Message.Should().Be("Solo se aprueba a alguien pendiente.");
    }

    [Fact]
    public async Task Owners_are_read_only() {
        await UnlockAsync();

        var owner = _people.People.Single(p => p.IsOwner);

        owner.Role.Should().Be("owner");
        new[] { owner.CanApprove, owner.CanBlock, owner.CanUnblock, owner.CanMakeReader, owner.CanMakeOperator }.Should().OnlyContain(can => !can);
        await owner.BlockCommand.ExecuteAsync(null);
        _channel.Calls.Should().NotContain(c => c.StartsWith("access."));
        _people.HasOwners.Should().BeTrue();
    }

    [Fact]
    public async Task The_filter_shows_only_the_chosen_state() {
        await UnlockAsync();

        _people.SelectedFilter = _people.Filters.Single(f => f.Filter == PeopleFilter.Pending);

        _people.People.Select(p => p.Name).Should().Equal("Ana");
        _people.Summary.Should().Be("1 de 3 personas · 1 pendientes");
    }

    [Fact]
    public async Task An_expired_session_locks_the_screen_again() {
        await UnlockAsync();
        _channel.ListError = new LocalControlError(LocalControlErrorCodes.Unauthorized, "La sesión no existe o venció: ingresa el PIN otra vez.");

        await _people.RefreshCommand.ExecuteAsync(null);

        _people.IsUnlocked.Should().BeFalse();
        _people.People.Should().BeEmpty();
        _session.IsOpen.Should().BeFalse();
        _pin.Message.Should().Be("La sesión no existe o venció: ingresa el PIN otra vez.");
    }

    [Fact]
    public async Task Idle_time_locks_and_ends_the_session() {
        await UnlockAsync();

        _time.Advance(TimeSpan.FromMinutes(16));
        _ticker.Fire(PeopleViewModel.IdleCheckInterval);
        await Task.Yield();

        _people.IsUnlocked.Should().BeFalse();
        _channel.EndedSessions.Should().Equal("tok-1");
        _pin.Message.Should().Be("La sesión se cerró por inactividad. Ingresa el PIN otra vez.");
    }

    [Fact]
    public async Task The_lock_button_ends_the_session_on_the_bot() {
        await UnlockAsync();

        await _people.LockNowCommand.ExecuteAsync(null);

        _channel.EndedSessions.Should().Equal("tok-1");
        _session.Token.Should().BeNull();
        _people.IsLocked.Should().BeTrue();
    }
}