using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Desktop.Controls;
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
    private readonly FakeDialogs _dialogs = new();
    private readonly FakeToasts _toasts = new();
    private readonly AdminSessionStore _session;
    private readonly PinViewModel _pin;
    private readonly PeopleViewModel _people;

    public PinAndPeopleViewModelTests() {
        _session = new AdminSessionStore(_time);
        _pin = new PinViewModel(_channel, _session, _time, _ticker);
        _people = new PeopleViewModel(new PeopleServices(_channel, _session, _dialogs, _toasts, _time, _ticker), _pin);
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
        _people.People.Select(p => p.Name).Should().Equal("Ana", "Luis", "Erick");
        _people.PendingCount.Should().Be(1);
        _people.IdleNote.Should().Be("Se bloquea sola tras 15 min sin uso");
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
        _toasts.Shown.Should().Equal(("Aprobaste a Ana como operador", MessageSeverity.Success));
        _people.Message.Should().BeNull();
        var row = _people.People.Single(p => p.Name == "Ana");
        row.State.Should().Be("Activa");
        row.Role.Should().Be("Operador");
        _people.PendingCount.Should().Be(0);
        _dialogs.Asked.Should().BeEmpty();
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

        owner.State.Should().Be("Dueño");
        owner.ShowsRole.Should().BeFalse();
        owner.HasCompactMenu.Should().BeFalse();
        new[] { owner.CanApprove, owner.CanBlock, owner.CanUnblock, owner.CanMakeReader, owner.CanMakeOperator }.Should().OnlyContain(can => !can);
        await owner.BlockCommand.ExecuteAsync(null);
        _channel.Calls.Should().NotContain(c => c.StartsWith("access."));
        _people.HasOwners.Should().BeTrue();
    }

    [Fact]
    public async Task The_filter_shows_only_the_chosen_state() {
        await UnlockAsync();

        _people.SelectedFilter = _people.Filters.Single(f => Equals(f.Value, PeopleFilter.Pending));

        _people.People.Select(p => p.Name).Should().Equal("Ana");
        _people.Summary.Should().Be("1 de 3 personas · 1 pendientes");
        _people.Filters.Select(f => f.Count).Should().Equal(3, 1, 1, 1);
    }

    [Fact]
    public async Task A_cleared_filter_selection_falls_back_to_everyone_instead_of_crashing() {
        _people.SelectedFilter = null!;

        await UnlockAsync();

        _people.SelectedFilter.Should().BeSameAs(_people.Filters[0]);
        _people.People.Should().HaveCount(3);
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

    [Fact]
    public async Task Search_matches_names_and_usernames_ignoring_case_and_accents_and_updates_the_counts() {
        await UnlockAsync();

        _people.SearchText = "ANA";
        _people.People.Select(p => p.Name).Should().Equal("Ana");
        _people.Filters.Select(f => f.Count).Should().Equal(1, 1, 0, 0);

        _people.SearchText = "@erick";
        _people.People.Select(p => p.Name).Should().Equal("Erick");

        _people.SearchText = "zzz";
        _people.IsEmpty.Should().BeTrue();
        _people.EmptyTitle.Should().Be("Nadie coincide con «zzz»");

        _people.ClearSearchCommand.Execute(null);
        _people.People.Should().HaveCount(3);
    }

    [Fact]
    public async Task Each_filter_has_its_own_empty_state() {
        _channel.People = [_channel.People[0]];
        await UnlockAsync();

        _people.SelectedFilter = _people.Filters.Single(f => Equals(f.Value, PeopleFilter.Pending));

        _people.IsEmpty.Should().BeTrue();
        _people.EmptyTitle.Should().Be("No hay solicitudes pendientes");
        _people.EmptyText.Should().Be("Cuando alguien le escriba al bot por primera vez, aparecerá aquí.");
    }

    [Fact]
    public async Task Show_pending_clears_the_search_and_selects_the_pending_filter() {
        await UnlockAsync();
        _people.SearchText = "Luis";

        _people.ShowPending();

        _people.SearchText.Should().BeEmpty();
        _people.Filter.Should().Be(PeopleFilter.Pending);
        _people.People.Select(p => p.Name).Should().Equal("Ana");
    }

    [Fact]
    public async Task Blocking_asks_first_and_does_nothing_when_cancelled() {
        await UnlockAsync();
        _dialogs.Answer = false;
        var ana = _people.People.Single(p => p.Name == "Ana");

        await ana.BlockCommand.ExecuteAsync(null);

        _dialogs.Asked.Should().ContainSingle();
        _dialogs.Asked[0].Title.Should().Be("¿Bloqueas a Ana?");
        _dialogs.Asked[0].Message.Should().Be("No podrá usar el bot hasta que la desbloquees.");
        _dialogs.Asked[0].IsDestructive.Should().BeTrue();
        _channel.Calls.Should().NotContain(c => c.StartsWith("access."));
    }

    [Fact]
    public async Task Blocking_once_confirmed_goes_to_the_bot_and_confirms_with_a_toast() {
        await UnlockAsync();
        _channel.OnChange = (_, _, _) => ChannelResult<AccessPersonInfo>.Success(_channel.People[1] with { State = "blocked" });

        await _people.People.Single(p => p.Name == "Ana").BlockCommand.ExecuteAsync(null);

        _channel.Calls.Should().Contain("access.Block:");
        _toasts.Shown.Select(t => t.Text).Should().Equal("Bloqueaste a Ana");
        _people.People.Single(p => p.Name == "Ana").State.Should().Be("Bloqueada");
    }

    [Fact]
    public async Task Rows_describe_the_person_with_username_channel_and_last_activity() {
        _channel.People = [_channel.People[1] with { LastSeenAt = _time.GetUtcNow().UtcDateTime.AddHours(-2) }];
        await UnlockAsync();

        var ana = _people.People.Single();

        ana.Meta.Should().Be("@anap · Telegram · visto hace 2 h");
        ana.StateKind.Should().Be(IAConector.Desktop.Controls.StatusKind.Warning);
        ana.HasMenu.Should().BeFalse();
        ana.HasCompactMenu.Should().BeTrue();
        ana.MenuName.Should().Be("Más acciones para Ana");
    }
}
