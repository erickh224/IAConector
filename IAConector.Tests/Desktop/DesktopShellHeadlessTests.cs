using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AwesomeAssertions;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Features.Shell;

namespace IAConector.Tests.Desktop;

public sealed class DesktopShellHeadlessTests {

    [Fact]
    public async Task The_real_views_render_every_page_without_binding_errors() {
        var texts = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness(realDialogs: true);
            panel.Channel.Status = StatusViewModelTests.RunningStatus(pending: 2);
            panel.Channel.People = [.. PanelHarness.SamplePeople(DateTime.UtcNow)];
            var window = new MainWindow { DataContext = panel.Shell, Width = 1280, Height = 800 };
            window.Show();
            await panel.Shell.StartAsync();
            var seen = new List<string> { window.Title! };
            foreach(var page in panel.Shell.Pages) {
                panel.Shell.SelectedPage = page;
                await Task.Delay(50);
                if(page == panel.Shell.PeoplePage) {
                    panel.Pin.Pin = "2468";
                    await panel.Pin.UnlockCommand.ExecuteAsync(null);
                    await Task.Delay(50);
                }

                window.UpdateLayout();
                seen.AddRange(VisibleTexts(window));
            }

            window.Close();
            return seen;
        }, CancellationToken.None);

        texts.Should().Contain("IAConector · Hermes");
        texts.Should().Contain("El bot está funcionando");
        texts.Should().Contain("Reiniciar");
        texts.Should().Contain("Solicitudes pendientes");
        texts.Should().Contain("Detalles técnicos");
        texts.Should().Contain("Ana Pérez");
        texts.Should().Contain("Aprobar como lector");
        texts.Should().Contain("Bloquear administración");
        texts.Should().Contain("Configuración");
        texts.Should().Contain("Apariencia");
        texts.Should().Contain("Repetir la configuración guiada");
    }

    [Fact]
    public async Task Without_configuration_the_window_shows_the_wizard_without_the_rail_and_returns_to_the_dashboard() {
        var result = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness(onboarding: OnboardingFlowFactory.Real);
            panel.Settings.Overview = FakeSettingsReader.Unconfigured;
            var window = new MainWindow { DataContext = panel.Shell, Width = 1024, Height = 700 };
            window.Show();
            await panel.Shell.StartAsync();
            var wizard = (OnboardingViewModel)panel.Flow;
            await OnboardingViewModelTests.WaitForAsync(() => wizard.IsActive);
            window.UpdateLayout();
            var railDuringWizard = window.GetVisualDescendants().OfType<NavRail>().Any(rail => rail.IsEffectivelyVisible);
            var wizardShown = window.GetVisualDescendants().OfType<OnboardingView>().Any(view => view.IsEffectivelyVisible);

            await wizard.LeaveCommand.ExecuteAsync(null);
            window.UpdateLayout();
            var railAfter = window.GetVisualDescendants().OfType<NavRail>().Any(rail => rail.IsEffectivelyVisible);
            window.Close();
            return (railDuringWizard, wizardShown, railAfter);
        }, CancellationToken.None);

        result.railDuringWizard.Should().BeFalse();
        result.wizardShown.Should().BeTrue();
        result.railAfter.Should().BeTrue();
    }

    [Fact]
    public async Task Review_on_home_opens_people_with_the_pending_filter_selected_in_the_view() {
        var result = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness();
            panel.Channel.Status = StatusViewModelTests.RunningStatus(pending: 2);
            panel.Channel.People = [.. PanelHarness.SamplePeople(DateTime.UtcNow)];
            var window = new MainWindow { DataContext = panel.Shell, Width = 1280, Height = 800 };
            window.Show();
            await panel.Shell.StartAsync();
            await panel.UnlockPeopleAsync();
            panel.Shell.SelectedPage = panel.Shell.HomePage;
            await Task.Delay(20);

            panel.Status.ReviewPendingCommand.Execute(null);
            await Task.Delay(50);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var filter = window.GetVisualDescendants().OfType<SegmentedFilter>().Single(f => f.IsEffectivelyVisible);
            var state = (panel.People.Filter, Selected: (filter.SelectedItem as SegmentedFilterItem)?.Label, Rows: panel.People.People.Count);
            window.Close();
            return state;
        }, CancellationToken.None);

        result.Filter.Should().Be(IAConector.Desktop.Features.People.PeopleFilter.Pending);
        result.Selected.Should().Be("Pendientes");
        result.Rows.Should().Be(2);
    }

    [Fact]
    public async Task Ctrl_clicking_the_selected_segment_keeps_it_selected() {
        var selected = await DesktopHeadless.Session.Dispatch(async () => {
            var items = new[] { new SegmentedFilterItem("Todas"), new SegmentedFilterItem("Pendientes") };
            var filter = new SegmentedFilter { ItemsSource = items, SelectedItem = items[1] };
            var window = DesktopHeadless.Show(filter, 400, 120, Avalonia.Styling.ThemeVariant.Light);
            window.UpdateLayout();
            var segment = window.GetVisualDescendants().OfType<ListBoxItem>().Single(item => item.IsSelected);
            var point = segment.TranslatePoint(new Point(6, 6), window)!.Value;

            window.MouseDown(point, MouseButton.Left, RawInputModifiers.Control);
            window.MouseUp(point, MouseButton.Left, RawInputModifiers.Control);
            await Task.Delay(20);
            Dispatcher.UIThread.RunJobs();

            window.Close();
            return (filter.SelectedItem as SegmentedFilterItem)?.Label;
        }, CancellationToken.None);

        selected.Should().Be("Pendientes");
    }

    [Fact]
    public async Task Stop_opens_the_confirmation_dialog_inside_the_window() {
        var texts = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness(realDialogs: true);
            panel.Channel.Status = StatusViewModelTests.RunningStatus();
            var window = new MainWindow { DataContext = panel.Shell, Width = 1024, Height = 700 };
            window.Show();
            await panel.Shell.StartAsync();

            var stopping = panel.Status.AskStopCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var shown = VisibleTexts(window).ToList();
            panel.DialogHost.Current!.Complete(false);
            await stopping;
            window.Close();
            return (shown, panel.Controller.Runs.Count);
        }, CancellationToken.None);

        texts.shown.Should().Contain("¿Detienes el bot?");
        texts.shown.Should().Contain("Detener el bot");
        texts.Count.Should().Be(0);
    }

    [Theory]
    [InlineData(640, true, false)]
    [InlineData(800, true, true)]
    [InlineData(1280, false, false)]
    public async Task The_rail_has_three_width_modes(int width, bool compact, bool labeled) {
        var rail = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness();
            panel.Channel.Status = StatusViewModelTests.RunningStatus(pending: 4);
            var window = new MainWindow { DataContext = panel.Shell, Width = width, Height = 600 };
            window.Show();
            await panel.Shell.StartAsync();
            window.UpdateLayout();
            DesktopHeadless.Capture(window, "panel", $"riel-{width}x600");
            var found = window.GetVisualDescendants().OfType<NavRail>().Single();
            var state = (found.IsCompact, found.ShowsCompactLabels, found.Bounds.Width, panel.Shell.Layout);
            window.Close();
            return state;
        }, CancellationToken.None);

        rail.IsCompact.Should().Be(compact);
        rail.ShowsCompactLabels.Should().Be(labeled);
        rail.Width.Should().Be(compact ? labeled ? 88 : 56 : 240);
        rail.Layout.Should().Be(ShellViewModel.LayoutFor(width));
    }

    [Fact]
    public async Task Ctrl_clicking_the_current_page_in_the_rail_keeps_it_open() {
        var selected = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness();
            var window = new MainWindow { DataContext = panel.Shell };
            window.Show();
            await Task.Delay(50);
            window.UpdateLayout();
            var current = window.GetVisualDescendants().OfType<ListBoxItem>().First();
            var point = current.TranslatePoint(new Point(10, 10), window)!.Value;

            window.MouseDown(point, MouseButton.Left, RawInputModifiers.Control);
            window.MouseUp(point, MouseButton.Left, RawInputModifiers.Control);
            Dispatcher.UIThread.RunJobs();

            window.Close();
            return panel.Shell.SelectedPage;
        }, CancellationToken.None);

        selected.Should().NotBeNull();
        selected!.Title.Should().Be("Inicio");
    }

    [Fact]
    public async Task Ctrl_and_a_number_switch_pages_from_the_keyboard() {
        var selected = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness();
            var window = new MainWindow { DataContext = panel.Shell };
            window.Show();
            await Task.Delay(20);
            window.KeyPress(Key.D3, RawInputModifiers.Control, PhysicalKey.Digit3, "3");
            Dispatcher.UIThread.RunJobs();
            window.Close();
            return panel.Shell.SelectedPage.Title;
        }, CancellationToken.None);

        selected.Should().Be("Configuración");
    }

    [Fact]
    public async Task Tab_goes_through_the_wizard_top_bar_then_the_step_and_ends_in_the_footer() {
        var order = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness(onboarding: OnboardingFlowFactory.Real);
            panel.Settings.Overview = FakeSettingsReader.Unconfigured;
            var window = new MainWindow { DataContext = panel.Shell, Width = 1280, Height = 800 };
            window.Show();
            await panel.Shell.StartAsync();
            await OnboardingViewModelTests.WaitForAsync(() => ((OnboardingViewModel)panel.Flow).IsActive);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var seen = new List<string>();
            for(var press = 0; press < 5; press++) {
                window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, null);
                Dispatcher.UIThread.RunJobs();
                seen.Add((window.FocusManager?.GetFocusedElement() as ContentControl)?.Content as string ?? "?");
            }

            window.Close();
            return seen;
        }, CancellationToken.None);

        order.Should().Equal("Salir y terminar después", "Volver a revisar", "Instalar…", "Cómo instalarla", "Comenzar");
    }

    [Fact]
    public async Task A_stray_enter_on_a_fresh_window_does_not_leave_the_welcome_step() {
        var steps = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness(onboarding: OnboardingFlowFactory.Real);
            panel.Settings.Overview = FakeSettingsReader.Unconfigured;
            var window = new MainWindow { DataContext = panel.Shell, Width = 1024, Height = 700 };
            window.Show();
            await panel.Shell.StartAsync();
            var wizard = (OnboardingViewModel)panel.Flow;
            await OnboardingViewModelTests.WaitForAsync(() => wizard.IsActive);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            await PressEnterAsync(window);
            await PressEnterAsync(window);
            var afterStrayEnters = wizard.Current.Kind;
            var title = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "PART_Title");
            var point = title.TranslatePoint(new Point(4, 4), window)!.Value;
            window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
            window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
            await PressEnterAsync(window);
            var afterClickAndEnter = wizard.Current.Kind;

            window.Close();
            return (afterStrayEnters, afterClickAndEnter);
        }, CancellationToken.None);

        steps.afterStrayEnters.Should().Be(OnboardingStep.Welcome);
        steps.afterClickAndEnter.Should().Be(OnboardingStep.Bot);
    }

    [Fact]
    public async Task Choosing_a_page_in_the_rail_moves_the_focus_to_its_title() {
        var focused = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness();
            panel.Channel.Status = StatusViewModelTests.RunningStatus();
            var window = new MainWindow { DataContext = panel.Shell, Width = 1280, Height = 800 };
            window.Show();
            await panel.Shell.StartAsync();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var seen = new List<string>();
            foreach(var index in new[] { 1, 2, 0 }) {
                var item = window.GetVisualDescendants().OfType<NavRail>().Single().GetVisualDescendants().OfType<ListBoxItem>().ElementAt(index);
                var point = item.TranslatePoint(new Point(10, 10), window)!.Value;
                window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
                await Task.Delay(30);
                Dispatcher.UIThread.RunJobs();
                seen.Add(FocusedHeading(window));
            }

            window.KeyPress(Key.D2, RawInputModifiers.Control, PhysicalKey.Digit2, "2");
            await Task.Delay(30);
            Dispatcher.UIThread.RunJobs();
            seen.Add(FocusedHeading(window));
            window.Close();
            return seen;
        }, CancellationToken.None);

        focused.Should().Equal("h1: Personas", "h1: Configuración", "h1: El bot está funcionando", "h1: Personas");
    }

    [Fact]
    public async Task Arrow_keys_in_the_rail_change_the_page_but_keep_the_focus_in_the_rail() {
        var result = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness();
            var window = new MainWindow { DataContext = panel.Shell, Width = 1280, Height = 800 };
            window.Show();
            await panel.Shell.StartAsync();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var first = window.GetVisualDescendants().OfType<NavRail>().Single().GetVisualDescendants().OfType<ListBoxItem>().First();
            first.Focus(NavigationMethod.Tab);

            window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            window.KeyRelease(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null);
            await Task.Delay(30);
            Dispatcher.UIThread.RunJobs();
            var state = (panel.Shell.SelectedPage.Title, Focused: window.FocusManager?.GetFocusedElement()?.GetType().Name);
            window.Close();
            return state;
        }, CancellationToken.None);

        result.Title.Should().Be("Personas");
        result.Focused.Should().Be(nameof(ListBoxItem));
    }

    [Fact]
    public async Task Rail_items_are_announced_by_name_and_pending_count() {
        var names = await DesktopHeadless.Session.Dispatch(async () => {
            var panel = new PanelHarness();
            panel.Channel.Status = StatusViewModelTests.RunningStatus(pending: 3);
            var window = new MainWindow { DataContext = panel.Shell, Width = 1280, Height = 800 };
            window.Show();
            await panel.Shell.StartAsync();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var found = window.GetVisualDescendants().OfType<NavRail>().Single().GetVisualDescendants().OfType<ListBoxItem>()
                .Select(item => Avalonia.Automation.AutomationProperties.GetName(item)).ToList();
            window.Close();
            return found;
        }, CancellationToken.None);

        names.Should().Equal("Inicio", "Personas, 3", "Configuración");
    }

    private static string FocusedHeading(Window window) {
        return window.FocusManager?.GetFocusedElement() is TextBlock text
            ? $"h{Avalonia.Automation.AutomationProperties.GetHeadingLevel(text)}: {text.Text}"
            : window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing";
    }

    private static async Task PressEnterAsync(Window window) {
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        await Task.Delay(30);
    }

    private static IEnumerable<string> VisibleTexts(Window window) {
        return window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)
            .Concat(window.GetVisualDescendants().OfType<ContentControl>().Where(b => b.IsEffectivelyVisible).Select(b => b.Content as string ?? string.Empty));
    }
}
