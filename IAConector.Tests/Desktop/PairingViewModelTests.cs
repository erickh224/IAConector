using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Features.Pairing;
using IAConector.Desktop.Services;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Tests.Desktop;

public sealed class PairingViewModelTests {

    private static readonly byte[] _pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly FakeBotChannel _channel = new();
    private readonly FakeSetupService _setup = new();
    private readonly FakeServiceController _controller = new();
    private readonly FakeLinks _links = new();
    private readonly FakeQrRenderer _qr = new();
    private readonly ManualTicker _ticker = new();
    private readonly AdminSessionStore _session = new(TimeProvider.System);
    private readonly PairingViewModel _pairing;

    public PairingViewModelTests() {
        _pairing = DesktopTestFactory.Pairing(_channel, _session, _ticker, _setup, _controller, _links, _qr);
    }

    [Fact]
    public void The_first_step_shows_a_BotFather_QR_and_opens_it_on_request() {
        _pairing.Activate();

        _pairing.Step.Should().Be(PairingStep.Bot);
        _pairing.BotFatherQr.Take(8).Should().Equal(_pngSignature);
        _qr.Rendered.Should().Contain("https://t.me/BotFather");
        _pairing.Folder.Should().Be("C:/repos");
        _pairing.OpenBotFatherCommand.Execute(null);
        _links.Opened.Should().Equal("https://t.me/BotFather");
    }

    [Fact]
    public async Task A_valid_token_is_saved_the_bot_restarts_and_the_owner_QR_appears() {
        _pairing.Token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0";

        await _pairing.ValidateTokenCommand.ExecuteAsync(null);

        _setup.TokensChecked.Should().Equal("123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0");
        _pairing.Token.Should().BeEmpty();
        _setup.BotSaves.Should().Be(1);
        _controller.Runs.Should().Equal(ServiceAction.Restart);
        _pairing.Step.Should().Be(PairingStep.Owner);
        _channel.Calls.Should().Contain("pairing.start:owner");
        _pairing.Link.Should().Be("https://t.me/MiConectorBot?start=iacCODE");
        _pairing.LinkQr!.Take(8).Should().Equal(_pngSignature);
        _qr.Rendered.Should().Contain("https://t.me/MiConectorBot?start=iacCODE");
    }

    [Fact]
    public async Task An_invalid_token_stays_on_the_first_step() {
        _setup.TokenCheck = new TelegramTokenCheck(null, "Telegram rechazó el token.");
        _pairing.Token = "malo";

        await _pairing.ValidateTokenCommand.ExecuteAsync(null);

        _pairing.Step.Should().Be(PairingStep.Bot);
        _pairing.BotFailed.Should().BeTrue();
        _pairing.BotMessage.Should().Be("Telegram rechazó el token.");
        _setup.BotSaves.Should().Be(0);
        _controller.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task Polling_shows_the_linked_owner_and_then_moves_on_to_the_group() {
        await KeepSavedBotAsync();
        var owner = new PairedOwnerInfo("777", "Ana", "ana");
        _channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Owner, id) with {
            State = PairingStates.Done, Link = null, Owner = owner, RestartRequired = true, Message = "Vinculado: Ana (@ana)."
        });

        _pairing.NextCommand.CanExecute(null).Should().BeFalse();
        _ticker.Fire(PairingViewModel.PollInterval);
        await WaitForAsync(() => _pairing.PairingDone);

        _pairing.PairingMessage.Should().Be("Vinculado: Ana (@ana).");
        _pairing.HasLink.Should().BeFalse();
        await _pairing.NextCommand.ExecuteAsync(null);
        _pairing.Step.Should().Be(PairingStep.Group);
        _channel.Calls.Should().Contain("pairing.start:group");
        _pairing.Link.Should().Contain("startgroup=");
    }

    [Fact]
    public async Task The_group_step_tells_what_is_missing_until_topics_are_on() {
        await KeepSavedBotAsync();
        _channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Owner, id) with { State = PairingStates.Done, Link = null });
        _ticker.Fire(PairingViewModel.PollInterval);
        await WaitForAsync(() => _pairing.PairingDone);
        await _pairing.NextCommand.ExecuteAsync(null);
        var group = new PairedGroupInfo("-4001", "Equipo", false, false, ["manage_topics", "delete_messages"], false);
        _channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Group, id) with {
            State = PairingStates.NeedsTopics, Link = null, Group = group, Message = "Faltan los temas."
        });

        _ticker.Fire(PairingViewModel.PollInterval);
        await WaitForAsync(() => _pairing.PairingMessage == "Faltan los temas.");

        _pairing.PairingDone.Should().BeFalse();
        _pairing.NextCommand.CanExecute(null).Should().BeFalse();
        _channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Group, id) with {
            State = PairingStates.Done, Link = null, Group = group with { TopicsEnabled = true, IsAdmin = true, MissingRights = [], Saved = true }, Message = "Grupo «Equipo» listo."
        });
        _ticker.Fire(PairingViewModel.PollInterval);
        await WaitForAsync(() => _pairing.PairingDone);
        _pairing.PairingMessage.Should().Be("Grupo «Equipo» listo.");
    }

    [Fact]
    public async Task Copy_puts_the_link_on_the_clipboard() {
        await KeepSavedBotAsync();

        await _pairing.CopyLinkCommand.ExecuteAsync(null);

        _links.Copied.Should().Equal("https://t.me/MiConectorBot?start=iacCODE");
        _pairing.CopyMessage.Should().StartWith("Copié el enlace");
    }

    [Fact]
    public async Task A_bot_that_is_still_starting_is_retried_on_the_next_tick() {
        var attempts = 0;
        _channel.OnStartPairing = kind => ++attempts == 1
            ? ChannelResult<PairingInfo>.Failure(FakeBotChannel.NotRunning)
            : ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(kind));

        await KeepSavedBotAsync();
        _pairing.PairingMessage.Should().Be("Esperando a que el bot arranque…");
        _pairing.HasLink.Should().BeFalse();

        _ticker.Fire(PairingViewModel.PollInterval);
        await WaitForAsync(() => _pairing.HasLink);
        attempts.Should().Be(2);
    }

    [Fact]
    public async Task When_the_bot_asks_for_the_PIN_the_step_unlocks_and_retries_with_the_session() {
        _channel.OnStartPairing = kind => _session.IsOpen
            ? ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(kind))
            : ChannelResult<PairingInfo>.Failure(new LocalControlError(LocalControlErrorCodes.Unauthorized, "La sesión no existe o venció: ingresa el PIN otra vez."));

        await KeepSavedBotAsync();
        _pairing.NeedsPin.Should().BeTrue();
        _pairing.Pin.Message.Should().Contain("ingresa el PIN");

        _pairing.Pin.Pin = "2468";
        await _pairing.Pin.UnlockCommand.ExecuteAsync(null);
        await WaitForAsync(() => _pairing.HasLink);

        _pairing.NeedsPin.Should().BeFalse();
        _channel.PairingTokens.Last().Should().Be("tok-1");
    }

    [Fact]
    public async Task A_new_code_cancels_the_previous_one() {
        await KeepSavedBotAsync();

        await _pairing.NewCodeCommand.ExecuteAsync(null);

        _channel.Calls.Should().ContainInOrder("pairing.start:owner", "pairing.cancel:p1", "pairing.start:owner");
    }

    [Fact]
    public async Task The_last_step_saves_folder_and_assistant_and_restarts_the_bot() {
        await KeepSavedBotAsync();
        _channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Owner, id) with { State = PairingStates.Done, Link = null });
        _ticker.Fire(PairingViewModel.PollInterval);
        await WaitForAsync(() => _pairing.PairingDone);
        await _pairing.NextCommand.ExecuteAsync(null);
        await _pairing.SkipGroupCommand.ExecuteAsync(null);
        _pairing.Step.Should().Be(PairingStep.Workspace);
        _pairing.Folder = "C:/trabajo";
        _pairing.AssistantName = "Hermes";

        await _pairing.SaveWorkspaceCommand.ExecuteAsync(null);

        _setup.Workspaces.Should().Equal(("C:/trabajo", "Hermes"));
        _controller.Runs.Should().Equal(ServiceAction.Restart);
        _pairing.Step.Should().Be(PairingStep.Finished);
        _pairing.FinishMessage.Should().StartWith("Listo: guardé la configuración y reinicié el bot");
        _channel.Calls.Should().Contain("pairing.cancel:p1");
    }

    private async Task KeepSavedBotAsync() {
        _controller.State = new BotProcessState(true, 42);
        _pairing.Activate();
        await _pairing.KeepSavedBotCommand.ExecuteAsync(null);
    }

    private static async Task WaitForAsync(Func<bool> condition) {
        for(var i = 0; i < 100 && !condition(); i++) {
            await Task.Delay(10);
        }

        condition().Should().BeTrue();
    }
}
