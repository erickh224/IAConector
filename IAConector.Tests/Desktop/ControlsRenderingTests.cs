using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AwesomeAssertions;
using CommunityToolkit.Mvvm.Input;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class ControlsRenderingTests {

    private static readonly Type[] _galleryControls = [
        typeof(AppLogo), typeof(AppMark), typeof(StatusPill), typeof(InlineMessage), typeof(SecretBox), typeof(FolderField),
        typeof(Card), typeof(KeyValueRow), typeof(ChecklistItem), typeof(Stepper), typeof(QrCard), typeof(QrCode),
        typeof(SegmentedFilter), typeof(NavRail), typeof(Toast), typeof(ProgressRing), typeof(ConfirmDialog), typeof(EmptyState)
    ];

    [Fact]
    public async Task Every_control_renders_its_template_in_light_and_dark() {
        var results = await DesktopHeadless.Session.Dispatch(() => {
            var rendered = new List<(string Theme, Type Control, bool Templated)>();
            var captured = new List<bool>();
            foreach(var theme in DesktopHeadless.Themes) {
                var window = DesktopHeadless.Show(ControlsGallery.Build(), 1280, 2200, theme);
                var descendants = window.GetVisualDescendants().ToList();
                foreach(var type in _galleryControls) {
                    var instances = descendants.Where(visual => visual.GetType() == type && visual.IsEffectivelyVisible).ToList();
                    var templated = instances.Count > 0 && instances.All(instance => instance is not TemplatedControl templatedControl || templatedControl.GetVisualChildren().Any());
                    rendered.Add((DesktopHeadless.ThemeName(theme), type, templated));
                }

                captured.Add(DesktopHeadless.Capture(window, "base-visual", $"galeria-controles-{DesktopHeadless.ThemeName(theme)}"));
                window.Close();
            }

            return (rendered, captured);
        }, CancellationToken.None);

        results.rendered.Where(result => !result.Templated).Select(result => $"{result.Theme}:{result.Control.Name}").Should().BeEmpty();
        results.captured.Should().AllSatisfy(ok => ok.Should().BeTrue());
    }

    [Fact]
    public async Task Theme_tokens_resolve_to_different_surfaces_in_light_and_dark() {
        var colors = await DesktopHeadless.Session.Dispatch(() => {
            var seen = new Dictionary<string, Avalonia.Media.Color?>();
            foreach(var theme in DesktopHeadless.Themes) {
                var card = new Card { Header = "Telegram", Content = new TextBlock { Text = "Grupo" } };
                var window = DesktopHeadless.Show(card, 400, 200, theme);
                seen[DesktopHeadless.ThemeName(theme)] = (card.Background as Avalonia.Media.ISolidColorBrush)?.Color;
                window.Close();
            }

            return seen;
        }, CancellationToken.None);

        colors["claro"].Should().Be(Avalonia.Media.Color.Parse("#FFFFFF"));
        colors["oscuro"].Should().Be(Avalonia.Media.Color.Parse("#1B1E26"));
    }

    [Theory]
    [InlineData(640, 480)]
    [InlineData(1024, 700)]
    [InlineData(1280, 800)]
    public async Task The_wizard_frame_adapts_to_the_window_width(int width, int height) {
        var layout = await DesktopHeadless.Session.Dispatch(() => {
            var states = new List<(bool SidePane, bool CompactStepper)>();
            foreach(var theme in DesktopHeadless.Themes) {
                var frame = SampleWizard();
                var window = DesktopHeadless.Show(frame, width, height, theme);
                var sidePane = frame.GetVisualDescendants().OfType<Border>().First(border => border.Name == "PART_StepperPane");
                var compact = frame.GetVisualDescendants().OfType<Stepper>().First(stepper => stepper.Name == "PART_CompactStepper");
                states.Add((sidePane.IsEffectivelyVisible, compact.IsEffectivelyVisible));
                DesktopHeadless.Capture(window, "base-visual", $"marco-asistente-{width}x{height}-{DesktopHeadless.ThemeName(theme)}");
                window.Close();
            }

            return states;
        }, CancellationToken.None);

        var wide = width >= WizardFrame.WideWidth;
        layout.Should().AllSatisfy(state => {
            state.SidePane.Should().Be(wide);
            state.CompactStepper.Should().Be(!wide);
        });
    }

    [Fact]
    public async Task The_dialog_host_shows_a_confirmation_and_returns_the_choice() {
        var outcome = await DesktopHeadless.Session.Dispatch(async () => {
            var dialogs = new DialogService();
            var host = new DialogHost { Content = new Button { Content = "Detener" } };
            dialogs.PropertyChanged += (_, _) => host.Request = dialogs.Current;
            var captures = new List<bool>();
            var window = DesktopHeadless.Show(host, 800, 500, ThemeVariant.Light);
            var pending = dialogs.ConfirmAsync(new ConfirmRequest("¿Detienes el bot?", "Deja de responder en Telegram hasta que lo inicies de nuevo.", "Detener el bot", isDestructive: true));
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var scrimVisible = host.GetVisualDescendants().OfType<Border>().First(border => border.Name == "PART_Scrim").IsEffectivelyVisible;
            var dangerVisible = host.GetVisualDescendants().OfType<Button>().First(button => button.Name == "PART_ConfirmDestructive").IsEffectivelyVisible;
            captures.Add(DesktopHeadless.Capture(window, "base-visual", "dialogo-confirmacion-claro"));
            window.RequestedThemeVariant = ThemeVariant.Dark;
            captures.Add(DesktopHeadless.Capture(window, "base-visual", "dialogo-confirmacion-oscuro"));
            host.GetVisualDescendants().OfType<Button>().First(button => button.Name == "PART_ConfirmDestructive")
                .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var confirmed = await pending;
            window.Close();
            return (scrimVisible, dangerVisible, confirmed, dialogs.Current);
        }, CancellationToken.None);

        outcome.scrimVisible.Should().BeTrue();
        outcome.dangerVisible.Should().BeTrue();
        outcome.confirmed.Should().BeTrue();
        outcome.Current.Should().BeNull();
    }

    internal static WizardFrame SampleWizard() {
        var noop = new RelayCommand(() => { });
        var checklist = new StackPanel { Spacing = 12 };
        checklist.Children.Add(new ChecklistItem { State = ChecklistState.Done, Text = "Bot agregado a «Mis sesiones»" });
        checklist.Children.Add(new ChecklistItem { State = ChecklistState.Active, Text = "Temas activados", Hint = "Activa «Temas»: nombre del grupo → Editar → Temas. Lo reviso solo." });
        checklist.Children.Add(new ChecklistItem { State = ChecklistState.Pending, Text = "Permiso para gestionar temas" });
        checklist.Children.Add(new ChecklistItem { State = ChecklistState.Optional, Text = "Permiso para eliminar mensajes" });
        var instructions = new StackPanel { Spacing = 16, MinWidth = 240 };
        instructions.Children.Add(new TextBlock { Text = "Escanea con tu teléfono, elige o crea el grupo y deja que el bot sea administrador.", Classes = { "Body" } });
        instructions.Children.Add(checklist);
        var content = new WrapPanel { ItemSpacing = 32, LineSpacing = 24 };
        content.Children.Add(new QrCard { Link = ControlsGallery.SampleLink, ExpiresAt = DateTimeOffset.Now.AddMinutes(8).AddSeconds(12), QrSize = 200, OpenCommand = noop });
        content.Children.Add(new Border { Width = 300, Child = instructions });
        return new WizardFrame {
            Title = "Conecta tu grupo con temas",
            Description = "Cada sesión de Claude Code tendrá su propio tema.",
            Steps = ControlsGallery.SampleSteps(2),
            BackCommand = noop,
            PrimaryText = "Continuar con tu espacio",
            PrimaryCommand = new RelayCommand(() => { }, () => false),
            ExitCommand = noop,
            Content = content
        };
    }
}
