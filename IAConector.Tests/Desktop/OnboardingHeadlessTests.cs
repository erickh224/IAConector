using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AwesomeAssertions;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class OnboardingHeadlessTests {

    private const string _token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0";

    [Fact]
    public async Task The_whole_wizard_can_be_completed_at_640x480_with_the_footer_buttons() {
        var visited = await DesktopHeadless.Session.Dispatch(async () => {
            var world = new WizardWorld();
            var titles = new List<string>();
            var window = DesktopHeadless.Show(new ContentControl { Content = world.Flow }, 640, 480, ThemeVariant.Light);
            await world.Flow.BeginAsync();

            await PressPrimaryAsync(window, titles);
            Type(window, "Token del bot", _token);
            await PressPrimaryAsync(window, titles);
            await PressPrimaryAsync(window, titles);
            await WaitAsync(() => world.Flow.Current == world.Flow.Owner && world.Flow.Owner.Link != null);
            titles.Add(Title(window));
            world.Channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Owner, id) with {
                State = PairingStates.Done, Owner = new PairedOwnerInfo("777", "Ana", "ana")
            });
            world.Ticker.Fire(OnboardingViewModel.PollInterval);
            await WaitAsync(() => world.Flow.Owner.IsPaired);
            world.Progress.Paired("Ana");
            await PressPrimaryAsync(window, titles);
            await WaitAsync(() => world.Flow.Group.Link != null);
            world.Channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(FakeBotChannel.Waiting(PairingKinds.Group, id) with {
                State = PairingStates.Done, Group = new PairedGroupInfo("-4001", "Mis sesiones", true, true, [], true)
            });
            world.Ticker.Fire(OnboardingViewModel.PollInterval);
            await WaitAsync(() => world.Flow.Group.IsPaired);
            await PressPrimaryAsync(window, titles);
            await PressPrimaryAsync(window, titles);
            await PressPrimaryAsync(window, titles);
            await WaitAsync(() => world.Flow.Done.IsSaved);
            titles.Add(Title(window));
            await PressPrimaryAsync(window, titles);
            window.Close();
            return (titles, world.Closed.Select(c => c.Outcome).ToList(), world.Controller.Runs.ToList());
        }, CancellationToken.None);

        visited.titles.Should().Equal(
            "Conecta tus sesiones de Claude Code con Telegram",
            "Crea tu bot de Telegram",
            "Crea tu bot de Telegram",
            "Vincúlate como dueño",
            "Vincúlate como dueño",
            "Conecta tu grupo con temas",
            "Elige dónde trabaja el bot",
            "Todo listo",
            "Tu asistente está conectado",
            "Tu asistente está conectado");
        visited.Item2.Should().Equal(OnboardingOutcome.Completed);
        visited.Item3.Should().Equal(ServiceAction.Restart, ServiceAction.Restart);
    }

    [Theory]
    [InlineData(640, 480)]
    [InlineData(1280, 800)]
    public async Task A_new_step_fades_and_slides_in_quickly_without_moving_the_layout(int width, int height) {
        var runs = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<(Rect LayoutAtStart, List<(double Opacity, double Offset, Rect Layout)> Frames)>();
            foreach(var theme in DesktopHeadless.Themes) {
                var world = new WizardWorld();
                var window = DesktopHeadless.Show(new ContentControl { Content = world.Flow }, width, height, theme);
                await world.Flow.BeginAsync();
                await AdvanceAnimationsAsync(WizardFrame.StepTransitionDuration);
                var body = window.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "PART_Body");

                await world.Flow.Welcome.PrimaryCommand.ExecuteAsync(null);
                window.UpdateLayout();
                var layoutAtStart = body.Bounds;
                var frames = new List<(double Opacity, double Offset, Rect Layout)>();
                var until = DateTime.UtcNow + WizardFrame.StepTransitionDuration + TimeSpan.FromMilliseconds(150);
                while(DateTime.UtcNow < until) {
                    await AdvanceAnimationsAsync(TimeSpan.Zero);
                    frames.Add((body.Opacity, ((TranslateTransform)body.RenderTransform!).Y, body.Bounds));
                    if(frames.Count == 4) {
                        DesktopHeadless.Capture(window, "transicion", $"paso-a-mitad-{width}x{height}-{DesktopHeadless.ThemeName(theme)}");
                    }
                }

                window.Close();
                world.Flow.Dispose();
                found.Add((layoutAtStart, frames));
            }

            return found;
        }, CancellationToken.None);

        WizardFrame.StepTransitionDuration.Should().BeLessThanOrEqualTo(TimeSpan.FromMilliseconds(200));
        foreach(var run in runs) {
            run.Frames.Should().Contain(frame => frame.Opacity < 0.9 && frame.Offset > 0);
            run.Frames.Should().OnlyContain(frame => frame.Layout == run.LayoutAtStart && frame.Offset <= WizardFrame.StepTransitionOffset);
            run.Frames[^1].Opacity.Should().Be(1);
            run.Frames[^1].Offset.Should().Be(0);
        }
    }

    [Fact]
    public async Task With_reduced_motion_a_new_step_appears_at_once() {
        var frame = await DesktopHeadless.Session.Dispatch(async () => {
            var world = new WizardWorld();
            var window = DesktopHeadless.Show(new ContentControl { Content = world.Flow }, 1024, 700, ThemeVariant.Light);
            Motion.SetReduce(window, true);
            await world.Flow.BeginAsync();
            var body = window.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "PART_Body");

            await world.Flow.Welcome.PrimaryCommand.ExecuteAsync(null);
            await AdvanceAnimationsAsync(TimeSpan.FromMilliseconds(40));
            var state = (body.Opacity, Offset: ((TranslateTransform)body.RenderTransform!).Y);
            window.Close();
            world.Flow.Dispose();
            return state;
        }, CancellationToken.None);

        frame.Opacity.Should().Be(1);
        frame.Offset.Should().Be(0);
    }

    [Theory]
    [InlineData(640, 480)]
    [InlineData(1024, 700)]
    [InlineData(1280, 800)]
    public async Task Every_step_renders_without_clipping_the_footer_in_both_themes(int width, int height) {
        var problems = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            foreach(var theme in DesktopHeadless.Themes) {
                foreach(var (name, arrange) in Scenarios) {
                    var world = new WizardWorld();
                    var window = DesktopHeadless.Show(new ContentControl { Content = world.Flow }, width, height, theme);
                    Motion.SetReduce(window, true);
                    world.Window = window;
                    await arrange(world);
                    await Task.Delay(30);
                    window.UpdateLayout();
                    found.AddRange(Check(window, name, width));
                    if(!DesktopHeadless.Capture(window, "asistente", $"{name}-{width}x{height}-{DesktopHeadless.ThemeName(theme)}")) {
                        found.Add($"{name}: no frame");
                    }

                    await world.Flow.LeaveCommand.ExecuteAsync(null);
                    window.Close();
                    world.Flow.Dispose();
                }
            }

            return found;
        }, CancellationToken.None);

        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task Key_steps_render_crisp_at_150_percent_scaling() {
        var problems = await DesktopHeadless.Session.Dispatch(async () => {
            var found = new List<string>();
            string[] names = ["02-bot", "05b-grupo-temas", "08-resumen"];
            foreach(var theme in DesktopHeadless.Themes) {
                foreach(var (name, arrange) in Scenarios.Where(s => names.Contains(s.Name))) {
                    var world = new WizardWorld();
                    var window = DesktopHeadless.Show(new ContentControl { Content = world.Flow }, 1024, 700, theme);
                    window.SetRenderScaling(1.5);
                    Motion.SetReduce(window, true);
                    world.Window = window;
                    await arrange(world);
                    await Task.Delay(30);
                    window.UpdateLayout();
                    found.AddRange(Check(window, name, 1024));
                    if(!DesktopHeadless.Capture(window, "escala-150", $"{name}-1024x700-150-{DesktopHeadless.ThemeName(theme)}")) {
                        found.Add($"{name}: no frame");
                    }

                    await world.Flow.LeaveCommand.ExecuteAsync(null);
                    window.Close();
                    world.Flow.Dispose();
                }
            }

            return found;
        }, CancellationToken.None);

        problems.Should().BeEmpty();
    }

    private static IEnumerable<(string Name, Func<WizardWorld, Task> Arrange)> Scenarios => [
        ("01-bienvenida", async w => {
            w.Setup.Snapshot = w.Setup.Snapshot with { Tools = OnboardingSamples.ToolList(herdr: false, claude: true) };
            await w.Flow.BeginAsync();
        }),
        ("02-bot", async w => await AtBotAsync(w)),
        ("02b-bot-token-invalido", async w => {
            await AtBotAsync(w);
            w.Flow.Bot.Token = "hola";
            w.Window!.UpdateLayout();
            w.Window.GetVisualDescendants().OfType<IAConector.Desktop.Controls.SecretBox>().Single().BringIntoView();
        }),
        ("02c-bot-validado", async w => {
            await AtBotAsync(w);
            w.Flow.Bot.Token = _token;
            await w.Flow.Bot.PrimaryCommand.ExecuteAsync(null);
        }),
        ("02d-bot-guardado", async w => {
            w.Progress.Progress = OnboardingSamples.WithBot;
            await w.Flow.RestartGuidedSetupAsync();
            await w.Flow.Welcome.PrimaryCommand.ExecuteAsync(null);
        }),
        ("03-encender", async w => {
            await AtBotAsync(w);
            w.Channel.Status = null;
            w.Flow.StartBot.ReplyInterval = TimeSpan.FromHours(1);
            w.Flow.Bot.Token = _token;
            await w.Flow.Bot.PrimaryCommand.ExecuteAsync(null);
            _ = w.Flow.Bot.PrimaryCommand.ExecuteAsync(null);
            await WaitAsync(() => w.Flow.StartBot.ReplyState == IAConector.Desktop.Controls.ChecklistState.Active);
        }),
        ("03b-encender-sin-programa", async w => {
            w.Controller.Result = new ServiceRunResult(false, "No encontré el programa iaconector. Instálalo con el instalador de IAConector y vuelve a intentar.");
            await AtBotAsync(w);
            w.Flow.Bot.Token = _token;
            await w.Flow.Bot.PrimaryCommand.ExecuteAsync(null);
            await w.Flow.Bot.PrimaryCommand.ExecuteAsync(null);
        }),
        ("04-dueno-esperando", BeginAtOwnerAsync),
        ("04b-dueno-vencido", async w => {
            await BeginAtOwnerAsync(w);
            await Poll(w, PairingKinds.Owner, info => info with { State = PairingStates.Expired, Link = null }, () => w.Flow.Owner.QrState == IAConector.Desktop.Controls.QrCardState.Expired);
        }),
        ("04c-dueno-listo", async w => {
            await BeginAtOwnerAsync(w);
            await Poll(w, PairingKinds.Owner, info => info with { State = PairingStates.Done, Owner = new PairedOwnerInfo("777", "Ana Pérez", "anaperez") }, () => w.Flow.Owner.IsPaired);
        }),
        ("04d-dueno-pin", async w => {
            w.Channel.OnStartPairing = _ => ChannelResult<PairingInfo>.Failure(new LocalControlError(LocalControlErrorCodes.Unauthorized, "La sesión no existe o venció: ingresa el PIN otra vez."));
            await BeginAtOwnerAsync(w);
        }),
        ("04e-dueno-sin-telegram", async w => {
            w.Channel.OnStartPairing = _ => ChannelResult<PairingInfo>.Failure(new LocalControlError(LocalControlErrorCodes.PairingUnavailable, "Telegram está apagado en el bot."));
            await BeginAtOwnerAsync(w);
        }),
        ("05-grupo-esperando", BeginAtGroupAsync),
        ("05b-grupo-temas", async w => {
            await BeginAtGroupAsync(w);
            var group = new PairedGroupInfo("-4001", "Mis sesiones", false, false, ["manage_topics", "delete_messages"], false);
            await Poll(w, PairingKinds.Group, info => info with { State = PairingStates.NeedsTopics, Group = group }, () => w.Flow.Group.Pairing?.State == PairingStates.NeedsTopics);
        }),
        ("05c-grupo-listo", async w => {
            await BeginAtGroupAsync(w);
            var group = new PairedGroupInfo("-4001", "Mis sesiones", true, true, ["delete_messages"], true);
            await Poll(w, PairingKinds.Group, info => info with { State = PairingStates.Done, Group = group }, () => w.Flow.Group.IsPaired);
        }),
        ("05d-grupo-crear-pin", async w => {
            w.Channel.Pin = new PinStateInfo(false, null);
            w.Channel.OnStartPairing = _ => ChannelResult<PairingInfo>.Failure(new LocalControlError(LocalControlErrorCodes.PinNotSet, "Crea un PIN."));
            await BeginAtGroupAsync(w);
        }),
        ("05e-grupo-alternativas", async w => {
            await BeginAtGroupAsync(w);
            w.Window!.UpdateLayout();
            foreach(var expander in w.Window!.GetVisualDescendants().OfType<Expander>()) {
                expander.IsExpanded = true;
                w.Window.UpdateLayout();
                expander.BringIntoView();
            }
        }),
        ("06-espacio", AtWorkspaceAsync),
        ("06b-espacio-avanzado-con-errores", async w => {
            await AtWorkspaceAsync(w);
            w.Flow.Workspace.ShowAdvanced = true;
            w.Flow.Workspace.Folder = "C:/no-existe";
            w.Flow.Workspace.AssistantName = "nombre/raro";
            w.Flow.Workspace.WritableSessions = "api, web";
            await w.Flow.Workspace.PrimaryCommand.ExecuteAsync(null);
        }),
        ("07-proteger", async w => {
            w.Channel.Pin = new PinStateInfo(false, null);
            await AtWorkspaceAsync(w);
            await w.Flow.Workspace.PrimaryCommand.ExecuteAsync(null);
        }),
        ("08-resumen", async w => {
            await AtWorkspaceAsync(w);
            await w.Flow.Workspace.PrimaryCommand.ExecuteAsync(null);
        }),
        ("08b-conectado", async w => {
            await AtWorkspaceAsync(w);
            await w.Flow.Workspace.PrimaryCommand.ExecuteAsync(null);
            await w.Flow.Done.PrimaryCommand.ExecuteAsync(null);
        }),
        ("08c-error-al-reiniciar", async w => {
            w.Controller.Result = new ServiceRunResult(false, "Reiniciar el bot: el servicio no respondió a tiempo.");
            await AtWorkspaceAsync(w);
            await w.Flow.Workspace.PrimaryCommand.ExecuteAsync(null);
            await w.Flow.Done.PrimaryCommand.ExecuteAsync(null);
        }),
        ("09-corto-agregar-dueno", async w => {
            w.Progress.Progress = FakeSetupProgressStore.Complete;
            await w.Flow.BeginShortFlowAsync(OnboardingStep.Owner);
        }),
        ("09b-corto-espacio", async w => {
            w.Progress.Progress = FakeSetupProgressStore.Complete;
            await w.Flow.BeginShortFlowAsync(OnboardingStep.Workspace);
        })
    ];

    private static async Task AtBotAsync(WizardWorld world) {
        await world.Flow.BeginAsync();
        await world.Flow.Welcome.PrimaryCommand.ExecuteAsync(null);
    }

    private static async Task BeginAtOwnerAsync(WizardWorld world) {
        world.Progress.Progress = OnboardingSamples.WithBot;
        await world.Flow.BeginAsync();
    }

    private static async Task BeginAtGroupAsync(WizardWorld world) {
        world.Progress.Progress = OnboardingSamples.WithOwner;
        await world.Flow.BeginAsync();
    }

    private static async Task AtWorkspaceAsync(WizardWorld world) {
        world.Progress.Progress = OnboardingSamples.WithGroup;
        await world.Flow.BeginAsync();
    }

    private static async Task Poll(WizardWorld world, string kind, Func<PairingInfo, PairingInfo> change, Func<bool> reached) {
        world.Channel.OnPairingStatus = id => ChannelResult<PairingInfo>.Success(change(FakeBotChannel.Waiting(kind, id)));
        world.Ticker.Fire(OnboardingViewModel.PollInterval);
        await WaitAsync(reached);
    }

    private static IEnumerable<string> Check(Window window, string name, int width) {
        var primary = window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "PART_Primary");
        if(primary is { IsVisible: true } && primary.TranslatePoint(new Point(primary.Bounds.Width, primary.Bounds.Height), window) is { } corner
            && (corner.X > width + 0.5 || corner.Y > window.Bounds.Height + 0.5)) {
            yield return $"{name}: primary button outside the window at {corner}";
        }

        var body = window.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(p => p.Name == "PART_Body");
        if(body != null && body.TranslatePoint(new Point(body.Bounds.Width, 0), window) is { } right && right.X > width + 0.5) {
            yield return $"{name}: body is wider than the window ({right.X})";
        }
    }

    private static string Title(Window window) {
        return window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "PART_Title").Text ?? "";
    }

    private static async Task PressPrimaryAsync(Window window, List<string> titles) {
        window.UpdateLayout();
        titles.Add(Title(window));
        var primary = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Primary");
        primary.IsEffectivelyVisible.Should().BeTrue();
        primary.IsEffectivelyEnabled.Should().BeTrue($"the primary button of «{titles[^1]}» should be enabled");
        primary.Command!.Execute(null);
        for(var i = 0; i < 50 && primary.Command is CommunityToolkit.Mvvm.Input.IAsyncRelayCommand { IsRunning: true }; i++) {
            await Task.Delay(10);
        }

        await Task.Delay(20);
    }

    private static void Type(Window window, string label, string text) {
        window.UpdateLayout();
        var box = window.GetVisualDescendants().OfType<TextBox>().First(t => Avalonia.Automation.AutomationProperties.GetName(t.FindAncestorOfType<IAConector.Desktop.Controls.SecretBox>() ?? (Control)t) == label);
        box.Text = text;
    }

    private static async Task AdvanceAnimationsAsync(TimeSpan duration) {
        var until = DateTime.UtcNow + duration;
        do {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Task.Delay(10);
        } while(DateTime.UtcNow < until);
    }

    private static async Task WaitAsync(Func<bool> condition) {
        for(var i = 0; i < 200 && !condition(); i++) {
            await Task.Delay(10);
        }

        condition().Should().BeTrue();
    }

    private sealed class WizardWorld {

        public WizardWorld() {
            Flow = DesktopTestFactory.Onboarding(Channel, Session, Ticker, Setup, Progress, Controller);
            Flow.Closed += (_, e) => Closed.Add(e);
        }

        public FakeBotChannel Channel { get; } = new() { Status = OnboardingViewModelTests.TelegramUp() };

        public FakeSetupService Setup { get; } = new();

        public FakeSetupProgressStore Progress { get; } = new();

        public FakeServiceController Controller { get; } = new();

        public ManualTicker Ticker { get; } = new();

        public AdminSessionStore Session { get; } = new(TimeProvider.System);

        public OnboardingViewModel Flow { get; }

        public List<OnboardingClosedEventArgs> Closed { get; } = [];

        public Window? Window { get; set; }
    }
}
