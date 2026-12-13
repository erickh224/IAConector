using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AwesomeAssertions;
using CommunityToolkit.Mvvm.Input;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

public sealed class DesktopControlsTests {

    [Fact]
    public void The_stepper_summarises_the_current_step_and_its_progress() {
        var stepper = new Stepper { Steps = ControlsGallery.SampleSteps(2) };

        stepper.Summary.Should().Be("Paso 3 de 5 · Grupo");
        stepper.Progress.Should().Be(60);
        stepper.Entries.Select(entry => entry.StatusText).Should().Equal("Hecho", "Hecho", "Paso actual", "Pendiente", "Pendiente");
        stepper.Entries[^1].IsLast.Should().BeTrue();
    }

    [Fact]
    public void The_stepper_follows_a_live_list_of_steps() {
        var steps = new System.Collections.ObjectModel.ObservableCollection<StepperStep>(ControlsGallery.SampleSteps(0));
        var stepper = new Stepper { Steps = steps };

        steps[0] = steps[0] with { State = StepState.Done };
        steps[1] = steps[1] with { State = StepState.Current };

        stepper.Summary.Should().Be("Paso 2 de 5 · Tú");
    }

    [Fact]
    public void The_countdown_reads_minutes_and_seconds_until_the_code_expires() {
        var now = new DateTimeOffset(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

        QrCard.FormatRemaining(now.AddMinutes(9).AddSeconds(41), now).Should().Be("Vence en 9:41");
        QrCard.FormatRemaining(now.AddSeconds(5), now).Should().Be("Vence en 0:05");
        QrCard.FormatRemaining(now.AddSeconds(-1), now).Should().Be("El código venció");
        QrCard.FormatRemaining(null, now).Should().BeNull();
    }

    [Fact]
    public void The_qr_geometry_keeps_the_quiet_zone_and_encodes_the_link() {
        var modules = QrCode.Encode(ControlsGallery.SampleLink)!;
        var size = modules.GetLength(0);

        size.Should().BeGreaterThan(25);
        Enumerable.Range(0, size).Should().AllSatisfy(index => {
            modules[0, index].Should().BeFalse();
            modules[index, size - 1].Should().BeFalse();
        });
        modules[4, 4].Should().BeTrue("the finder pattern starts right after the 4-module quiet zone");
        QrCode.Encode(string.Empty).Should().BeNull();
    }

    [Fact]
    public async Task Toasts_disappear_after_four_seconds_and_never_pile_up() {
        var ticker = new ManualTicker();
        var toasts = new ToastService(ticker);

        toasts.Show("Enlace copiado");
        toasts.Show("Persona aprobada");
        toasts.Show("Cambios guardados");
        toasts.Show("Otro aviso", MessageSeverity.Info);

        toasts.Items.Select(toast => toast.Text).Should().Equal("Persona aprobada", "Cambios guardados", "Otro aviso");
        ticker.Fire(ToastService.Duration);
        toasts.Items.Should().BeEmpty();
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_new_confirmation_cancels_the_one_still_open() {
        var dialogs = new DialogService();
        var first = dialogs.ConfirmAsync(new ConfirmRequest("¿Detienes el bot?", "Deja de responder.", "Detener el bot", isDestructive: true));
        var second = dialogs.ConfirmAsync(new ConfirmRequest("¿Bloqueas a Ana?", "No podrá usar el bot.", "Bloquear", isDestructive: true));

        (await first).Should().BeFalse();
        dialogs.Current!.Title.Should().Be("¿Bloqueas a Ana?");
        dialogs.Current.Complete(true);
        (await second).Should().BeTrue();
        dialogs.Current.Should().BeNull();
    }

    [Fact]
    public void Appearance_preferences_survive_a_restart_and_default_to_the_system_theme_with_motion() {
        var folder = Path.Combine(Path.GetTempPath(), "iaconector-theme-" + Guid.NewGuid().ToString("N"));
        try {
            var store = new AppearancePreferenceStore(folder);
            store.Load().Should().Be(AppearancePreferences.Default);

            store.Save(new AppearancePreferences(ThemePreference.Dark));
            new AppearanceService(store).ApplyReduceMotion(true);

            new AppearancePreferenceStore(folder).Load().Should().Be(new AppearancePreferences(ThemePreference.Dark, ReduceMotion: true));
            File.ReadAllText(store.FilePath).Should().Contain("\"theme\": \"dark\"").And.Contain("\"reduce_motion\": true");
            File.WriteAllText(store.FilePath, "{\"theme\": \"light\"}");
            new AppearancePreferenceStore(folder).Load().Should().Be(new AppearancePreferences(ThemePreference.Light));
            File.WriteAllText(store.FilePath, "{ roto");
            new AppearancePreferenceStore(folder).Load().Should().Be(AppearancePreferences.Default);
        } finally {
            if(Directory.Exists(folder)) {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public void Each_preference_maps_to_its_theme_variant() {
        AppearanceService.ToVariant(ThemePreference.System).Should().Be(ThemeVariant.Default);
        AppearanceService.ToVariant(ThemePreference.Light).Should().Be(ThemeVariant.Light);
        AppearanceService.ToVariant(ThemePreference.Dark).Should().Be(ThemeVariant.Dark);
    }

    [Fact]
    public async Task Status_pills_and_messages_never_rely_on_color_alone() {
        var (pillIcons, pillNames, live) = await DesktopHeadless.Session.Dispatch(() => {
            var kinds = Enum.GetValues<StatusKind>().Select(kind => new StatusPill { Kind = kind, Text = kind.ToString() }).ToList();
            var error = new InlineMessage { Severity = MessageSeverity.Error, Title = "El bot no respondió", Message = "Revisa el log." };
            var panel = new StackPanel();
            panel.Children.AddRange(kinds);
            panel.Children.Add(error);
            var window = DesktopHeadless.Show(panel, 400, 400, ThemeVariant.Light);
            var icons = kinds.Select(pill => pill.ResolvedIcon != null).ToList();
            var names = kinds.Select(pill => Avalonia.Automation.AutomationProperties.GetName(pill)).ToList();
            var setting = Avalonia.Automation.AutomationProperties.GetLiveSetting(error);
            window.Close();
            return (icons, names, setting);
        }, CancellationToken.None);

        pillIcons.Should().AllSatisfy(hasIcon => hasIcon.Should().BeTrue());
        pillNames.Should().Equal(Enum.GetNames<StatusKind>());
        live.Should().Be(Avalonia.Automation.AutomationLiveSetting.Assertive);
    }

    [Fact]
    public async Task The_secret_box_hides_the_text_until_revealed_and_keeps_two_way_text() {
        var (hidden, revealed, invalidClass) = await DesktopHeadless.Session.Dispatch(() => {
            var box = new SecretBox { Text = "123:abc", Validation = FieldValidation.Invalid, ValidationMessage = "Ese texto no parece un token" };
            var window = DesktopHeadless.Show(box, 400, 120, ThemeVariant.Light);
            var inner = box.GetVisualDescendants().OfType<TextBox>().First();
            var wasHidden = inner.PasswordChar != default && !inner.RevealPassword;
            box.IsRevealed = true;
            window.UpdateLayout();
            var nowRevealed = inner.RevealPassword;
            inner.Text = "456:def";
            var invalid = inner.Classes.Contains("invalid");
            window.Close();
            return (wasHidden, nowRevealed && box.Text == "456:def", invalid);
        }, CancellationToken.None);

        hidden.Should().BeTrue();
        revealed.Should().BeTrue();
        invalidClass.Should().BeTrue();
    }

    [Fact]
    public async Task Clicking_the_eye_on_the_secret_box_shows_and_hides_the_text() {
        var (afterFirstClick, afterSecondClick) = await DesktopHeadless.Session.Dispatch(async () => {
            var box = new SecretBox { Text = "123:abc" };
            var window = DesktopHeadless.Show(box, 400, 120, ThemeVariant.Light);
            window.UpdateLayout();
            var inner = box.GetVisualDescendants().OfType<TextBox>().First();
            var eye = box.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(b => b.Name == "PART_Reveal");
            var point = eye.TranslatePoint(new Point(eye.Bounds.Width / 2, eye.Bounds.Height / 2), window)!.Value;

            async Task<bool> ClickAsync() {
                window.MouseDown(point, MouseButton.Left, RawInputModifiers.None);
                window.MouseUp(point, MouseButton.Left, RawInputModifiers.None);
                await Task.Delay(20);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                return box.IsRevealed && inner.RevealPassword;
            }

            var first = await ClickAsync();
            var second = await ClickAsync();
            window.Close();
            return (first, second);
        }, CancellationToken.None);

        afterFirstClick.Should().BeTrue();
        afterSecondClick.Should().BeFalse();
    }

    [Fact]
    public async Task Alt_left_in_the_wizard_runs_back() {
        var backs = await DesktopHeadless.Session.Dispatch(() => {
            var count = 0;
            var frame = ControlsRenderingTests.SampleWizard();
            frame.BackCommand = new RelayCommand(() => count++);
            var window = DesktopHeadless.Show(frame, 1024, 700, ThemeVariant.Light);
            frame.FocusTitle();
            window.KeyPress(Key.Left, RawInputModifiers.Alt, PhysicalKey.ArrowLeft, null);
            window.Close();
            return count;
        }, CancellationToken.None);

        backs.Should().Be(1);
    }

    [Fact]
    public async Task The_selected_segment_is_marked_by_an_accent_bar_that_reaches_3_to_1_in_both_themes() {
        var seen = await DesktopHeadless.Session.Dispatch(() => {
            var found = new List<(bool OnlySelectedMarked, double Contrast)>();
            foreach(var theme in DesktopHeadless.Themes) {
                var items = new[] { new SegmentedFilterItem("Todas", count: 6), new SegmentedFilterItem("Pendientes", count: 2), new SegmentedFilterItem("Activas", count: 3) };
                var filter = new SegmentedFilter { ItemsSource = items, SelectedItem = items[1] };
                var window = DesktopHeadless.Show(filter, 640, 200, theme);
                window.UpdateLayout();
                var indicators = filter.GetVisualDescendants().OfType<ListBoxItem>()
                    .Select(item => (item.IsSelected, Bar: item.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Indicator"),
                        Back: item.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_Background")))
                    .ToList();
                var selected = indicators.Single(i => i.IsSelected);
                var contrast = TokenContrastTests.ContrastRatio(Hex(selected.Bar.Background), Hex(selected.Back.Background));
                found.Add((indicators.All(i => i.Bar.IsEffectivelyVisible == i.IsSelected), contrast));
                window.Close();
            }

            return found;
        }, CancellationToken.None);

        seen.Should().AllSatisfy(s => {
            s.OnlySelectedMarked.Should().BeTrue();
            s.Contrast.Should().BeGreaterThanOrEqualTo(3.0);
        });
    }

    [Theory]
    [InlineData("Cambiar…", "Bot", "Cambiar: Bot")]
    [InlineData("Agregar dueño", "Dueños", "Agregar dueño: Dueños")]
    [InlineData("Cambiar…", null, "Cambiar")]
    [InlineData(null, "Bot", null)]
    public void A_setting_action_is_announced_with_its_row(string? action, string? label, string? expected) {
        SettingRow.NameFor(action, label).Should().Be(expected);
    }

    private static string Hex(Avalonia.Media.IBrush? brush) {
        var color = ((Avalonia.Media.ISolidColorBrush)brush!).Color;
        return $"#{color.R:X2}{color.G:X2}{color.B:X2}";
    }
}
