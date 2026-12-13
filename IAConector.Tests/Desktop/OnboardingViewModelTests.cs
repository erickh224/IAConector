using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Services;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Tests.Desktop;

public sealed class OnboardingViewModelTests {

    private const string _token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0";

    private readonly FakeBotChannel _channel = new() { Status = TelegramUp() };
    private readonly FakeSetupService _setup = new();
    private readonly FakeSetupProgressStore _progress = new();
    private readonly FakeServiceController _controller = new();
    private readonly FakeLinks _links = new();
    private readonly FakeToasts _toasts = new();
    private readonly ManualTicker _ticker = new();
    private readonly AdminSessionStore _session = new(TimeProvider.System);
    private readonly List<OnboardingClosedEventArgs> _closed = [];
    private OnboardingViewModel? _flow;

    private OnboardingViewModel Flow {
        get {
            if(_flow == null) {
                _flow = DesktopTestFactory.Onboarding(_channel, _session, _ticker, _setup, _progress, _controller, _links, _toasts);
                _flow.Closed += (_, e) => _closed.Add(e);
            }

            return _flow;
        }
    }

    internal static BotStatusInfo TelegramUp() {
        return StatusViewModelTests.RunningStatus() with { Telegram = new TelegramStatusInfo(TelegramModes.Polling, true, DateTimeOffset.UtcNow) };
    }

    [Fact]
    public void The_starting_step_is_the_first_thing_the_configuration_is_missing() {
        OnboardingViewModel.StartingStep(SetupProgress.Empty).Should().Be(OnboardingStep.Welcome);
        OnboardingViewModel.StartingStep(SetupProgress.Empty with { LoadProblem = "roto" }).Should().Be(OnboardingStep.Welcome);
        OnboardingViewModel.StartingStep(OnboardingSamples.WithBot).Should().Be(OnboardingStep.Owner);
        OnboardingViewModel.StartingStep(OnboardingSamples.WithOwner).Should().Be(OnboardingStep.Group);
        OnboardingViewModel.StartingStep(OnboardingSamples.WithOwner with { PrivateChatOnly = true }).Should().Be(OnboardingStep.Workspace);
        OnboardingViewModel.StartingStep(OnboardingSamples.WithGroup).Should().Be(OnboardingStep.Workspace);
        OnboardingViewModel.StartingStep(FakeSetupProgressStore.Complete).Should().Be(OnboardingStep.Done);
    }

    [Fact]
    public void Setup_is_needed_until_token_owner_group_and_folder_are_saved() {
        _progress.Progress = OnboardingSamples.WithGroup;
        Flow.NeedsSetup.Should().BeTrue();

        _progress.Progress = FakeSetupProgressStore.Complete;
        Flow.RefreshProgress();

        Flow.NeedsSetup.Should().BeFalse();
    }

    [Fact]
    public async Task A_fresh_start_welcomes_and_warns_about_missing_tools_without_blocking() {
        _setup.Snapshot = _setup.Snapshot with { Tools = OnboardingSamples.ToolList(herdr: false, claude: true) };

        await Flow.BeginAsync();

        Flow.Current.Should().BeSameAs(Flow.Welcome);
        Flow.Steps.Should().BeNull();
        Flow.BackCommand.Should().BeNull();
        Flow.ExitCommand.Should().NotBeNull();
        Flow.Welcome.Tools.Select(t => (t.Name, t.State)).Should().Equal(("herdr", ChecklistState.Warning), ("Claude Code", ChecklistState.Done));
        Flow.Welcome.Tools[0].HelpUrl.Should().Be(ToolCheck.HerdrUrl);
        Flow.Welcome.Tools[0].Detail.Should().StartWith("No lo encontré en el PATH");
        Flow.Welcome.ToolsMissing.Should().BeTrue();
        Flow.Welcome.PrimaryCommand.CanExecute(null).Should().BeTrue();

        await Flow.Welcome.PrimaryCommand.ExecuteAsync(null);

        Flow.Current.Should().BeSameAs(Flow.Bot);
        Flow.Steps!.Select(s => s.State).Should().Equal(StepState.Current, StepState.Pending, StepState.Pending, StepState.Pending, StepState.Pending);
    }

    [Fact]
    public async Task The_token_shape_is_checked_while_typing_and_blocks_validation() {
        await OpenBotStepAsync();

        Flow.Bot.Token = "hola";

        Flow.Bot.TokenValidation.Should().Be(FieldValidation.Invalid);
        Flow.Bot.TokenMessage.Should().Be(BotStepViewModel.TokenShapeProblem);
        Flow.Bot.PrimaryCommand.CanExecute(null).Should().BeFalse();

        Flow.Bot.Token = _token;

        Flow.Bot.TokenValidation.Should().Be(FieldValidation.None);
        Flow.Bot.PrimaryText.Should().Be("Validar token");
        Flow.Bot.PrimaryCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task A_valid_token_is_cleared_from_the_field_and_the_step_offers_to_continue() {
        await OpenBotStepAsync();
        Flow.Bot.Token = _token;

        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);

        _setup.TokensChecked.Should().Equal(_token);
        Flow.Bot.Token.Should().BeEmpty();
        Flow.Bot.ValidatedText.Should().Be("@MiConectorBot está listo");
        Flow.Bot.PrimaryText.Should().Be("Continuar");
        Flow.Bot.AsksForToken.Should().BeFalse();
        Flow.Current.Should().BeSameAs(Flow.Bot);
        _setup.BotSaves.Should().Be(0);
    }

    [Fact]
    public async Task A_token_Telegram_rejects_says_why_next_to_the_field() {
        _setup.TokenCheck = new TelegramTokenCheck(null, "Telegram no reconoce ese token. Cópialo de nuevo desde @BotFather.");
        await OpenBotStepAsync();
        Flow.Bot.Token = _token;

        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);

        Flow.Bot.IsValidated.Should().BeFalse();
        Flow.Bot.TokenValidation.Should().Be(FieldValidation.Invalid);
        Flow.Bot.TokenMessage.Should().Be("Telegram no reconoce ese token. Cópialo de nuevo desde @BotFather.");
        Flow.Current.Should().BeSameAs(Flow.Bot);
    }

    [Fact]
    public async Task Continuing_saves_the_token_starts_the_bot_and_shows_the_owner_code() {
        await OpenBotStepAsync();
        Flow.Bot.Token = _token;
        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);

        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);

        _setup.BotSaves.Should().Be(1);
        _controller.Runs.Should().Equal(ServiceAction.Restart);
        Flow.StartBot.SaveState.Should().Be(ChecklistState.Done);
        Flow.StartBot.ReplyState.Should().Be(ChecklistState.Done);
        Flow.Current.Should().BeSameAs(Flow.Owner);
        _channel.Calls.Should().Contain("pairing.start:owner");
        Flow.Owner.Link.Should().Be("https://t.me/MiConectorBot?start=iacCODE");
        Flow.Owner.QrState.Should().Be(QrCardState.Active);
        Flow.Owner.StatusText.Should().Be("Esperando a que toques «Iniciar» en Telegram…");
        Flow.Owner.PrimaryCommand.CanExecute(null).Should().BeFalse();
        Flow.Steps!.Select(s => s.State).Should().Equal(StepState.Done, StepState.Current, StepState.Pending, StepState.Pending, StepState.Pending);
    }

    [Fact]
    public async Task Keeping_the_saved_bot_checks_it_and_does_not_restart_a_bot_that_already_listens() {
        _progress.Progress = OnboardingSamples.WithBot;
        await Flow.RestartGuidedSetupAsync();
        await Flow.Welcome.PrimaryCommand.ExecuteAsync(null);

        Flow.Bot.ShowsSavedChoice.Should().BeTrue();
        Flow.Bot.UseSavedBot.Should().BeTrue();
        Flow.Bot.KeepSavedBotText.Should().Be("Seguir con @MiConectorBot");
        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);

        _setup.TokensChecked.Should().Equal("(saved)");
        _setup.BotSaves.Should().Be(0);
        _controller.Runs.Should().BeEmpty();
        Flow.Current.Should().BeSameAs(Flow.Owner);
    }

    [Fact]
    public async Task A_missing_bot_program_explains_how_to_install_it() {
        _controller.Result = new ServiceRunResult(false, "No encontré el programa iaconector. Instálalo con el instalador de IAConector y vuelve a intentar.");
        await ValidateAndContinueAsync();

        Flow.Current.Should().BeSameAs(Flow.StartBot);
        Flow.StartBot.Failed.Should().BeTrue();
        Flow.StartBot.BotMissing.Should().BeTrue();
        Flow.StartBot.ErrorTitle.Should().Be("No encontré el bot instalado");
        Flow.StartBot.StartState.Should().Be(ChecklistState.Error);
        Flow.StartBot.PrimaryText.Should().Be("Reintentar");

        Flow.StartBot.OpenInstallGuideCommand.Execute(null);

        _links.Opened.Should().Equal(StartBotStepViewModel.InstallUrl);
    }

    [Fact]
    public async Task A_bot_that_never_answers_can_be_retried() {
        _channel.Status = null;
        await ValidateAndContinueAsync();

        Flow.StartBot.ErrorTitle.Should().Be("El bot no respondió");
        Flow.StartBot.ReplyState.Should().Be(ChecklistState.Error);
        _channel.Calls.Count(c => c == "status").Should().Be(StartBotStepViewModel.ReplyAttempts);

        _channel.Status = TelegramUp();
        await Flow.StartBot.PrimaryCommand.ExecuteAsync(null);

        Flow.Current.Should().BeSameAs(Flow.Owner);
    }

    [Fact]
    public async Task A_bot_with_Telegram_off_is_reported_instead_of_waiting_forever() {
        _channel.Status = StatusViewModelTests.RunningStatus() with { Telegram = new TelegramStatusInfo(TelegramModes.Disabled, null, null) };
        await ValidateAndContinueAsync();

        Flow.StartBot.ErrorTitle.Should().Be("Tu bot no tiene Telegram activo");
        Flow.Current.Should().BeSameAs(Flow.StartBot);
    }

    [Fact]
    public async Task The_owner_code_is_polled_every_three_seconds_until_someone_taps_start() {
        await BeginAtOwnerAsync();
        _channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Owner, id) with {
            State = PairingStates.Done, Link = null, Owner = new PairedOwnerInfo("777", "Ana", "ana"), RestartRequired = true
        });

        OnboardingViewModel.PollInterval.Should().Be(TimeSpan.FromSeconds(3));
        _ticker.Fire(OnboardingViewModel.PollInterval);
        await WaitForAsync(() => Flow.Owner.IsPaired);

        Flow.Owner.QrState.Should().Be(QrCardState.Done);
        Flow.Owner.DoneText.Should().Be("Listo, Ana (@ana): quedaste como dueño");
        Flow.Owner.Link.Should().Be("https://t.me/MiConectorBot?start=iacCODE");
        Flow.Owner.PrimaryText.Should().Be("Continuar con tu grupo");
        Flow.Owner.PrimaryCommand.CanExecute(null).Should().BeTrue();
        Flow.RestartRequired.Should().BeTrue();
    }

    [Fact]
    public async Task An_expired_code_is_dimmed_and_can_be_regenerated() {
        await BeginAtOwnerAsync();
        _channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Owner, id) with { State = PairingStates.Expired, Link = null });
        _ticker.Fire(OnboardingViewModel.PollInterval);
        await WaitForAsync(() => Flow.Owner.QrState == QrCardState.Expired);

        Flow.Owner.StatusText.Should().Be(PairingStepViewModel.ExpiredText);
        await Flow.Owner.RegenerateCommand.ExecuteAsync(null);

        _channel.Calls.Count(c => c == "pairing.start:owner").Should().Be(2);
        Flow.Owner.QrState.Should().Be(QrCardState.Active);
    }

    [Fact]
    public async Task Going_back_cancels_the_pending_code_and_returns_to_the_bot() {
        await BeginAtOwnerAsync();

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Flow.BackCommand!).ExecuteAsync(null);

        _channel.Calls.Should().Contain("pairing.cancel:p1");
        Flow.Current.Should().BeSameAs(Flow.Bot);
    }

    [Fact]
    public async Task Leaving_to_finish_later_cancels_the_code_and_closes_as_exited() {
        await BeginAtOwnerAsync();

        await Flow.LeaveCommand.ExecuteAsync(null);

        _channel.Calls.Should().Contain("pairing.cancel:p1");
        _closed.Select(c => c.Outcome).Should().Equal(OnboardingOutcome.Exited);
        Flow.IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Copying_the_link_confirms_with_a_toast() {
        await BeginAtOwnerAsync();

        await Flow.Owner.CopyLinkCommand.ExecuteAsync(null);
        Flow.Owner.OpenLinkCommand.Execute(null);

        _links.Copied.Should().Equal("https://t.me/MiConectorBot?start=iacCODE");
        _links.Opened.Should().Equal("https://t.me/MiConectorBot?start=iacCODE");
        _toasts.Shown.Should().Equal(("Enlace copiado", MessageSeverity.Success));
    }

    [Fact]
    public async Task A_bot_without_Telegram_offers_to_start_it_again() {
        _channel.OnStartPairing = _ => ChannelResult<PairingInfo>.Failure(new LocalControlError(LocalControlErrorCodes.PairingUnavailable,
            "Telegram está apagado en el bot: guarda el token del bot y reinícialo antes de vincular."));

        await BeginAtOwnerAsync();

        Flow.Owner.ProblemTitle.Should().Be("Tu bot no tiene Telegram activo");
        Flow.Owner.ProblemActionText.Should().Be("Volver a encenderlo");
        Flow.Owner.ProblemAction.Should().BeSameAs(Flow.Owner.StartBotAgainCommand);
        _channel.OnStartPairing = kind => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(kind));

        await Flow.Owner.StartBotAgainCommand.ExecuteAsync(null);

        Flow.Current.Should().BeSameAs(Flow.Owner);
        Flow.Owner.HasProblem.Should().BeFalse();
        Flow.Owner.Link.Should().NotBeNull();
    }

    [Fact]
    public async Task A_bot_that_is_still_starting_is_retried_on_the_next_tick() {
        var attempts = 0;
        _channel.OnStartPairing = kind => ++attempts == 1
            ? ChannelResult<PairingInfo>.Failure(FakeBotChannel.NotRunning)
            : ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(kind));

        await BeginAtOwnerAsync();
        Flow.Owner.ProblemTitle.Should().Be("Tu bot no está encendido");

        _ticker.Fire(OnboardingViewModel.PollInterval);
        await WaitForAsync(() => Flow.Owner.Link != null);

        attempts.Should().Be(2);
        Flow.Owner.HasProblem.Should().BeFalse();
    }

    [Fact]
    public async Task When_the_bot_asks_for_the_PIN_the_step_unlocks_and_retries_with_the_session() {
        _channel.OnStartPairing = kind => _session.IsOpen
            ? ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(kind))
            : ChannelResult<PairingInfo>.Failure(new LocalControlError(LocalControlErrorCodes.Unauthorized, "La sesión no existe o venció: ingresa el PIN otra vez."));

        await BeginAtOwnerAsync();
        Flow.Owner.NeedsPin.Should().BeTrue();
        Flow.Owner.ShowsCode.Should().BeFalse();
        Flow.Pin.IsUnlocking.Should().BeTrue();

        Flow.Pin.Pin = "2468";
        await Flow.Pin.UnlockCommand.ExecuteAsync(null);
        await WaitForAsync(() => Flow.Owner.Link != null);

        Flow.Owner.NeedsPin.Should().BeFalse();
        _channel.PairingTokens.Last().Should().Be("tok-1");
    }

    [Fact]
    public async Task A_bot_with_owners_and_no_PIN_asks_to_create_one_before_linking_the_group() {
        _channel.Pin = new PinStateInfo(false, null);
        _channel.OnStartPairing = kind => _session.IsOpen
            ? ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(kind))
            : ChannelResult<PairingInfo>.Failure(new LocalControlError(LocalControlErrorCodes.PinNotSet, "Este bot ya tiene owners: crea un PIN de administración antes de vincular algo más."));
        _progress.Progress = OnboardingSamples.WithOwner;
        await Flow.BeginAsync();

        Flow.Group.NeedsPin.Should().BeTrue();
        Flow.Pin.IsCreating.Should().BeTrue();
        Flow.Group.PinReason.Should().StartWith("Tu bot ya tiene dueño");

        Flow.Pin.Pin = "2468";
        Flow.Pin.PinConfirmation = "2468";
        await Flow.Pin.CreateCommand.ExecuteAsync(null);
        await WaitForAsync(() => Flow.Group.Link != null);

        _channel.Calls.Should().ContainInOrder("pin.set", "pairing.start:group");
    }

    [Fact]
    public async Task The_group_checklist_follows_what_Telegram_reports() {
        _progress.Progress = OnboardingSamples.WithOwner;
        await Flow.BeginAsync();
        var group = new PairedGroupInfo("-4001", "Mis sesiones", false, false, [TelegramAdminRights.ManageTopics, TelegramAdminRights.DeleteMessages], false);

        Flow.Current.Should().BeSameAs(Flow.Group);
        Flow.Group.Added.State.Should().Be(ChecklistState.Active);
        Flow.Group.DeleteMessages.State.Should().Be(ChecklistState.Optional);

        await PollGroupAsync(PairingStates.NeedsTopics, group);
        Flow.Group.Added.Should().BeEquivalentTo(new { Text = "Bot agregado a «Mis sesiones»", State = ChecklistState.Done });
        Flow.Group.Topics.State.Should().Be(ChecklistState.Active);
        Flow.Group.Topics.Hint.Should().StartWith("Activa «Temas»");
        Flow.Group.ManageTopics.State.Should().Be(ChecklistState.Pending);
        Flow.Group.PrimaryCommand.CanExecute(null).Should().BeFalse();

        await PollGroupAsync(PairingStates.NeedsRights, group with { TopicsEnabled = true });
        Flow.Group.Topics.State.Should().Be(ChecklistState.Done);
        Flow.Group.ManageTopics.State.Should().Be(ChecklistState.Active);
        Flow.Group.DeleteMessages.State.Should().Be(ChecklistState.Optional);

        await PollGroupAsync(PairingStates.Done, group with { TopicsEnabled = true, IsAdmin = true, MissingRights = [TelegramAdminRights.DeleteMessages], Saved = true });
        Flow.Group.Checks.Take(3).Select(c => c.State).Should().AllBeEquivalentTo(ChecklistState.Done);
        Flow.Group.DeleteMessages.State.Should().Be(ChecklistState.Optional);
        Flow.Group.DeleteHint.Should().Contain("«Eliminar mensajes»");
        Flow.Group.DoneText.Should().Be("Grupo «Mis sesiones» listo");
        Flow.Group.PrimaryCommand.CanExecute(null).Should().BeTrue();
        Flow.LinkedGroupTitle.Should().Be("Mis sesiones");
    }

    [Fact]
    public async Task The_hidden_alternatives_open_the_manual_setup_or_keep_only_the_private_chat() {
        _progress.Progress = OnboardingSamples.WithOwner;
        var manual = 0;
        Flow.ManualSetupRequested += (_, _) => manual++;
        await Flow.BeginAsync();

        Flow.Group.UseManualSetupCommand.Execute(null);
        await Flow.Group.UsePrivateChatOnlyCommand.ExecuteAsync(null);

        manual.Should().Be(1);
        _progress.PrivateChatChoices.Should().Be(1);
        _channel.Calls.Should().Contain("pairing.cancel:p1");
        Flow.Current.Should().BeSameAs(Flow.Workspace);
    }

    [Fact]
    public async Task The_workspace_validates_the_folder_and_the_assistant_name_in_place() {
        _progress.Progress = OnboardingSamples.WithGroup;
        await Flow.BeginAsync();
        Flow.Workspace.Folder.Should().Be("C:/repos");
        Flow.Workspace.HasAssistant.Should().BeTrue();

        Flow.Workspace.Folder = "C:/no-existe";
        Flow.Workspace.AssistantName = "nombre/raro";
        await Flow.Workspace.PrimaryCommand.ExecuteAsync(null);

        Flow.Current.Should().BeSameAs(Flow.Workspace);
        Flow.Workspace.FolderValidation.Should().Be(FieldValidation.Invalid);
        Flow.Workspace.FolderMessage.Should().Be(WorkspaceStepViewModel.MissingFolderProblem);
        Flow.Workspace.AssistantProblem.Should().Be(UserConfigSetupInput.InvalidAssistantNameMessage);

        Flow.Workspace.HasAssistant = false;
        Flow.Workspace.Folder = "C:/repos";

        Flow.Workspace.AssistantProblem.Should().BeNull();
        Flow.Workspace.FolderValidation.Should().Be(FieldValidation.Valid);
    }

    [Fact]
    public async Task Without_a_PIN_the_optional_protection_step_comes_before_the_summary_and_can_be_skipped() {
        _channel.Pin = new PinStateInfo(false, null);
        _progress.Progress = OnboardingSamples.WithGroup;
        await Flow.BeginAsync();

        await Flow.Workspace.PrimaryCommand.ExecuteAsync(null);

        Flow.Current.Should().BeSameAs(Flow.Protect);
        Flow.Protect.SecondaryText.Should().Be("Omitir por ahora");
        Flow.Steps!.Last().State.Should().Be(StepState.Current);
        Flow.Protect.SecondaryCommand.Execute(null);
        await WaitForAsync(() => Flow.Current == Flow.Done);

        Flow.Protect.Created.Should().BeFalse();
        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Flow.BackCommand!).ExecuteAsync(null);
        Flow.Current.Should().BeSameAs(Flow.Protect);
    }

    [Fact]
    public async Task Creating_the_PIN_in_the_protection_step_moves_on_to_the_summary() {
        _channel.Pin = new PinStateInfo(false, null);
        _progress.Progress = OnboardingSamples.WithGroup;
        await Flow.BeginAsync();
        await Flow.Workspace.PrimaryCommand.ExecuteAsync(null);

        Flow.Protect.PrimaryCommand.CanExecute(null).Should().BeFalse();
        Flow.Pin.Pin = "2468";
        Flow.Pin.PinConfirmation = "2468";
        Flow.Protect.PrimaryCommand.CanExecute(null).Should().BeTrue();
        await Flow.Protect.PrimaryCommand.ExecuteAsync(null);
        await WaitForAsync(() => Flow.Current == Flow.Done);

        Flow.Protect.Created.Should().BeTrue();
        _channel.Calls.Should().Contain("pin.set");
    }

    [Fact]
    public async Task With_a_PIN_already_set_the_workspace_goes_straight_to_the_summary() {
        _progress.Progress = OnboardingSamples.WithGroup;
        await Flow.BeginAsync();

        await Flow.Workspace.PrimaryCommand.ExecuteAsync(null);

        Flow.Current.Should().BeSameAs(Flow.Done);
        Flow.Done.Rows.Select(r => r.Label).Should().Equal("Bot", "Dueño", "Grupo", "Carpeta", "Asistente", "Avanzado");
    }

    [Fact]
    public async Task Finishing_saves_the_workspace_with_the_advanced_options_restarts_and_clears_the_key() {
        _progress.Progress = OnboardingSamples.WithGroup;
        await Flow.BeginAsync();
        Flow.Workspace.HasAssistant = false;
        Flow.Workspace.WritableSessions = "api, web";
        Flow.Workspace.AnthropicKey = "sk-ant-1";
        await Flow.Workspace.PrimaryCommand.ExecuteAsync(null);
        Flow.Done.Rows.Single(r => r.Label == "Avanzado").Value.Should().Be("Escritura: api, web · Anthropic: llave nueva");

        await Flow.Done.PrimaryCommand.ExecuteAsync(null);

        _progress.Workspaces.Should().Equal(new WorkspaceForm("C:/repos", null, "api, web", "sk-ant-1"));
        Flow.Workspace.AnthropicKey.Should().BeEmpty();
        _controller.Runs.Should().Equal(ServiceAction.Restart);
        Flow.Done.IsSaved.Should().BeTrue();
        Flow.Done.Title.Should().Be("Tu asistente está conectado");
        Flow.Done.PrimaryText.Should().Be("Ir al panel");
        Flow.BackCommand.Should().BeNull();
        Flow.ExitCommand.Should().BeNull();
        Flow.Steps!.Select(s => s.State).Should().AllBeEquivalentTo(StepState.Done);

        await Flow.Done.PrimaryCommand.ExecuteAsync(null);

        _closed.Select(c => c.Outcome).Should().Equal(OnboardingOutcome.Completed);
        Flow.NeedsSetup.Should().BeFalse();
    }

    [Fact]
    public async Task A_failed_save_keeps_everything_that_was_typed() {
        _progress.SaveResult = new SetupSaveResult(false, "No pude guardar la configuración: el disco está lleno");
        _progress.Progress = OnboardingSamples.WithGroup;
        await Flow.BeginAsync();
        Flow.Workspace.AnthropicKey = "sk-ant-1";
        await Flow.Workspace.PrimaryCommand.ExecuteAsync(null);

        await Flow.Done.PrimaryCommand.ExecuteAsync(null);

        Flow.Done.IsSaveFailed.Should().BeTrue();
        Flow.Done.Problem.Should().Be("No pude guardar la configuración: el disco está lleno");
        Flow.Done.PrimaryText.Should().Be("Guardar y reiniciar el bot");
        Flow.Workspace.AnthropicKey.Should().Be("sk-ant-1");
        _controller.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failed_restart_after_saving_offers_to_retry_it() {
        _controller.Result = new ServiceRunResult(false, "Reiniciar el bot: no se pudo.");
        _progress.Progress = OnboardingSamples.WithGroup;
        await Flow.BeginAsync();
        await Flow.Workspace.PrimaryCommand.ExecuteAsync(null);

        await Flow.Done.PrimaryCommand.ExecuteAsync(null);

        Flow.Done.IsRestartFailed.Should().BeTrue();
        Flow.Done.Problem.Should().Be("Reiniciar el bot: no se pudo.");
        _controller.Result = new ServiceRunResult(true, "Listo.");
        await Flow.Done.RetryRestartCommand.ExecuteAsync(null);

        Flow.Done.IsSaved.Should().BeTrue();
        _progress.Workspaces.Should().HaveCount(1);
    }

    [Fact]
    public async Task A_failed_restart_does_not_say_everything_is_ready() {
        _controller.Result = new ServiceRunResult(false, "Reiniciar el bot: no se pudo.");
        _progress.Progress = OnboardingSamples.WithGroup;
        await Flow.BeginAsync();
        await Flow.Workspace.PrimaryCommand.ExecuteAsync(null);
        var changed = new List<string?>();
        Flow.Done.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await Flow.Done.PrimaryCommand.ExecuteAsync(null);

        Flow.Done.Title.Should().Be("Falta reiniciar el bot");
        Flow.Done.Description.Should().Be("Tu configuración quedó guardada. El bot la toma cuando se reinicia.");
        changed.Should().Contain([nameof(DoneStepViewModel.Title), nameof(DoneStepViewModel.Description)]);
    }

    [Fact]
    public async Task Change_in_the_summary_goes_back_to_that_step() {
        _progress.Progress = FakeSetupProgressStore.Complete;
        await Flow.BeginAsync();
        Flow.Current.Should().BeSameAs(Flow.Done);

        await Flow.Done.ChangeCommand.ExecuteAsync(OnboardingStep.Workspace);

        Flow.Current.Should().BeSameAs(Flow.Workspace);
    }

    [Fact]
    public async Task Resuming_keeps_the_wizard_where_it_was() {
        await OpenBotStepAsync();
        Flow.Bot.Token = _token;
        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);

        await Flow.ResumeAsync();

        Flow.Current.Should().BeSameAs(Flow.Bot);
        Flow.Bot.IsValidated.Should().BeTrue();
    }

    [Fact]
    public async Task Leaving_the_page_cancels_the_code_and_coming_back_generates_a_new_one_in_the_same_step() {
        await BeginAtOwnerAsync();

        await Flow.PauseAsync();
        _ticker.Fire(OnboardingViewModel.PollInterval);
        await Flow.ResumeAsync();

        _channel.Calls.Should().ContainInOrder("pairing.start:owner", "pairing.cancel:p1", "pairing.start:owner");
        _channel.Calls.Should().NotContain(c => c.StartsWith("pairing.status", StringComparison.Ordinal));
        Flow.Current.Should().BeSameAs(Flow.Owner);
        Flow.IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Coming_back_with_an_owner_already_paired_shows_it_instead_of_a_new_code() {
        _progress.Progress = OnboardingSamples.WithOwner;
        await Flow.BeginAsync();

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Flow.BackCommand!).ExecuteAsync(null);

        Flow.Current.Should().BeSameAs(Flow.Owner);
        Flow.Owner.IsSettled.Should().BeTrue();
        Flow.Owner.OwnersText.Should().Be("Ya eres dueño: Erick");
        Flow.Owner.PrimaryCommand.CanExecute(null).Should().BeTrue();
        _channel.Calls.Should().NotContain("pairing.start:owner");
    }

    [Fact]
    public async Task The_short_flow_for_another_owner_shows_only_that_step_and_cancel_closes_it() {
        _progress.Progress = FakeSetupProgressStore.Complete;

        await Flow.BeginShortFlowAsync(OnboardingStep.Owner);

        Flow.IsShortFlow.Should().BeTrue();
        Flow.Steps.Should().BeNull();
        Flow.ExitCommand.Should().BeNull();
        Flow.BackText.Should().Be("Cancelar");
        Flow.Owner.Title.Should().Be("Agrega un dueño");
        Flow.Owner.PrimaryText.Should().Be("Listo");
        _channel.Calls.Should().Contain("pairing.start:owner");

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)Flow.BackCommand!).ExecuteAsync(null);

        _channel.Calls.Should().Contain("pairing.cancel:p1");
        _closed.Select(c => c.Outcome).Should().Equal(OnboardingOutcome.Cancelled);
    }

    [Fact]
    public async Task The_short_flow_for_the_workspace_saves_right_away_and_asks_for_a_restart() {
        _progress.Progress = FakeSetupProgressStore.Complete;
        await Flow.BeginShortFlowAsync(OnboardingStep.Workspace);
        Flow.Workspace.PrimaryText.Should().Be("Guardar");

        await Flow.Workspace.PrimaryCommand.ExecuteAsync(null);

        _progress.Workspaces.Should().HaveCount(1);
        _controller.Runs.Should().BeEmpty();
        _closed.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Outcome = OnboardingOutcome.Saved, RestartRequired = true });
    }

    [Fact]
    public async Task The_short_flow_for_the_bot_validates_starts_it_and_closes() {
        _progress.Progress = FakeSetupProgressStore.Complete;
        await Flow.BeginShortFlowAsync(OnboardingStep.Bot);
        Flow.Bot.UseAnotherBot = true;
        Flow.Bot.Token = _token;
        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);

        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);

        _setup.BotSaves.Should().Be(1);
        _controller.Runs.Should().Equal(ServiceAction.Restart);
        _closed.Select(c => c.Outcome).Should().Equal(OnboardingOutcome.Saved);
        _channel.Calls.Should().NotContain("pairing.start:owner");
    }

    private async Task OpenBotStepAsync() {
        await Flow.BeginAsync();
        await Flow.Welcome.PrimaryCommand.ExecuteAsync(null);
    }

    private async Task ValidateAndContinueAsync() {
        await OpenBotStepAsync();
        Flow.Bot.Token = _token;
        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);
        await Flow.Bot.PrimaryCommand.ExecuteAsync(null);
    }

    private async Task BeginAtOwnerAsync() {
        _progress.Progress = OnboardingSamples.WithBot;
        await Flow.BeginAsync();
        Flow.Current.Should().BeSameAs(Flow.Owner);
    }

    private async Task PollGroupAsync(string state, PairedGroupInfo group) {
        _channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Group, id) with { State = state, Link = null, Group = group, Message = state });
        _ticker.Fire(OnboardingViewModel.PollInterval);
        await WaitForAsync(() => Flow.Group.Pairing?.State == state);
    }

    internal static async Task WaitForAsync(Func<bool> condition) {
        for(var i = 0; i < 200 && !condition(); i++) {
            await Task.Delay(10);
        }

        condition().Should().BeTrue();
    }
}
