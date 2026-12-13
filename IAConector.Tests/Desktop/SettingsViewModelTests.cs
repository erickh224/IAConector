using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Settings;
using IAConector.Desktop.Features.Onboarding;
using IAConector.Desktop.Services;
using Microsoft.Extensions.Configuration;

namespace IAConector.Tests.Desktop;

public sealed class SettingsViewModelTests {

    private readonly PanelHarness _panel = new();

    private SettingsViewModel Settings => _panel.SettingsPage;

    [Fact]
    public void Each_section_shows_the_current_value_in_plain_words() {
        Settings.Bot.Should().Be("@MiConectorBot");
        Settings.Owners.Should().Be("Erick");
        Settings.OwnerAction.Should().Be("Agregar dueño");
        Settings.Group.Should().Be("Grupo con temas vinculado");
        Settings.Folder.Should().Be("C:\\repos");
        Settings.WritableSessions.Should().Be("api, web");
        Settings.Assistant.Should().Be("«Hermes»");
        Settings.AnthropicKey.Should().Be("Sin llave");
        Settings.IsComplete.Should().BeTrue();
        Settings.ConfigPath.Should().Be(FakeSettingsReader.Complete.ConfigPath);
    }

    [Fact]
    public void An_empty_configuration_reads_as_missing_and_invites_to_link_the_first_owner() {
        _panel.Settings.Overview = FakeSettingsReader.Unconfigured;

        Settings.Refresh();

        Settings.Bot.Should().Be("Sin bot");
        Settings.Owners.Should().Be("Nadie vinculado como dueño");
        Settings.OwnerAction.Should().Be("Vincular dueño");
        Settings.Group.Should().Be("Sin grupo");
        Settings.WritableSessions.Should().Be("Ninguna");
        Settings.Assistant.Should().Be("Sin asistente central");
        Settings.IsComplete.Should().BeFalse();
    }

    [Theory]
    [InlineData(OnboardingSection.Bot)]
    [InlineData(OnboardingSection.Owner)]
    [InlineData(OnboardingSection.Group)]
    [InlineData(OnboardingSection.Workspace)]
    [InlineData(OnboardingSection.Claude)]
    [InlineData(OnboardingSection.ManualSetup)]
    public void Change_asks_for_the_short_flow_of_that_section(OnboardingSection section) {
        OnboardingRequest? asked = null;
        Settings.OnboardingRequested += (_, request) => asked = request;

        Settings.ChangeCommand.Execute(section);

        asked.Should().Be(new OnboardingRequest(section));
    }

    [Fact]
    public void Choosing_a_theme_applies_it_at_once_and_the_initial_selection_does_not() {
        _panel.Appearance.Applied.Should().BeEmpty();
        Settings.SelectedTheme.Value.Should().Be(ThemePreference.System);

        Settings.SelectedTheme = Settings.Themes.Single(t => Equals(t.Value, ThemePreference.Dark));

        _panel.Appearance.Applied.Should().Equal(ThemePreference.Dark);
        Settings.Themes.Select(t => t.Label).Should().Equal("Sistema", "Claro", "Oscuro");
    }

    [Fact]
    public void A_cleared_theme_selection_goes_back_to_the_current_theme_without_applying_anything() {
        Settings.SelectedTheme = null!;

        Settings.SelectedTheme.Value.Should().Be(ThemePreference.System);
        _panel.Appearance.Applied.Should().BeEmpty();
    }

    [Fact]
    public void Turning_reduce_motion_on_saves_it_and_loading_it_does_not() {
        _panel.Appearance.MotionApplied.Should().BeEmpty();
        Settings.ReduceMotion.Should().BeFalse();

        Settings.ReduceMotion = true;

        _panel.Appearance.MotionApplied.Should().Equal(true);
    }

    [Fact]
    public async Task Restart_now_restarts_the_bot_and_clears_the_notice() {
        Settings.RestartNowCommand.CanExecute(null).Should().BeFalse();
        Settings.MarkRestartRequired();

        await Settings.RestartNowCommand.ExecuteAsync(null);

        _panel.Controller.Runs.Should().Equal(ServiceAction.Restart);
        Settings.RestartPending.Should().BeFalse();
        _panel.Toasts.Shown.Should().Equal(("Listo.", MessageSeverity.Success));
    }

    [Fact]
    public async Task A_failed_restart_keeps_the_notice_and_shows_why() {
        _panel.Controller.Result = new ServiceRunResult(false, "No encontré el programa iaconector.");
        Settings.MarkRestartRequired();

        await Settings.RestartNowCommand.ExecuteAsync(null);

        Settings.RestartPending.Should().BeTrue();
        Settings.Problem.Should().Be("No encontré el programa iaconector.");
    }

    [Fact]
    public void Autostart_starts_off_when_nothing_is_installed() {
        Settings.AutostartLoaded.Should().BeTrue();
        Settings.AutostartOn.Should().BeFalse();
        Settings.AutostartStateText.Should().Be("Apagado");
        Settings.CanToggleAutostart.Should().BeTrue();
        _panel.Controller.AutostartChanges.Should().BeEmpty();
    }

    [Fact]
    public async Task Turning_autostart_on_installs_it_and_confirms() {
        Settings.AutostartOn = true;
        await Settings.AutostartUpdate;

        _panel.Controller.AutostartChanges.Should().Equal(true);
        Settings.AutostartOn.Should().BeTrue();
        Settings.AutostartStateText.Should().Be("Activado");
        Settings.AutostartProblem.Should().BeNull();
        _panel.Toasts.Shown.Should().Equal(("Listo: el bot arranca solo y vuelve si se cae.", MessageSeverity.Success));
    }

    [Fact]
    public async Task Turning_autostart_off_removes_it() {
        _panel.Controller.Autostart = new AutostartStatus(true, false, false);
        await Settings.RefreshAutostartAsync();
        Settings.AutostartOn.Should().BeTrue();

        Settings.AutostartOn = false;
        await Settings.AutostartUpdate;

        _panel.Controller.AutostartChanges.Should().Equal(false);
        Settings.AutostartStateText.Should().Be("Apagado");
    }

    [Fact]
    public async Task A_failed_change_shows_why_and_puts_the_switch_back_where_it_really_is() {
        _panel.Controller.AutostartResult = new ServiceRunResult(false, "Registro la tarea IAConector-app: Falló (código 1): Acceso denegado.");

        Settings.AutostartOn = true;
        await Settings.AutostartUpdate;

        Settings.AutostartOn.Should().BeFalse();
        Settings.AutostartProblem.Should().Be("Registro la tarea IAConector-app: Falló (código 1): Acceso denegado.");
        Settings.AutostartBusy.Should().BeFalse();
        _panel.Toasts.Shown.Should().BeEmpty();
    }

    [Fact]
    public async Task A_task_paused_by_stop_keeps_the_switch_on_with_a_note() {
        _panel.Controller.Autostart = new AutostartStatus(true, true, false);

        await Settings.RefreshAutostartAsync();

        Settings.AutostartOn.Should().BeTrue();
        Settings.AutostartStateText.Should().Be("En pausa");
        Settings.ShowsAutostartPaused.Should().BeTrue();
        Settings.AutostartPausedNote.Should().Be(SettingsViewModel.PausedNote(UserConfigFile.CurrentPlatform));
        _panel.Controller.AutostartChanges.Should().BeEmpty();
    }

    [Fact]
    public async Task An_old_task_can_be_updated_to_the_supervised_one() {
        _panel.Controller.Autostart = new AutostartStatus(true, false, true);
        await Settings.RefreshAutostartAsync();
        Settings.ShowsAutostartOutdated.Should().BeTrue();

        await Settings.UpdateAutostartCommand.ExecuteAsync(null);

        _panel.Controller.AutostartChanges.Should().Equal(true);
        Settings.ShowsAutostartOutdated.Should().BeFalse();
    }

    [Theory]
    [InlineData(UserConfigPlatform.Windows, "Con el Programador de tareas de Windows: lo enciende al iniciar sesión y, si se cae, lo vuelve a levantar en segundos.", "Detuviste el bot: vuelve cuando lo inicies desde Inicio.")]
    [InlineData(UserConfigPlatform.MacOS, "Con launchd de macOS: lo enciende al iniciar sesión y lo vuelve a levantar si se cae.", "El bot está detenido: vuelve cuando lo inicies desde Inicio o al iniciar sesión otra vez.")]
    [InlineData(UserConfigPlatform.Linux, "Con systemd de tu usuario: lo enciende al iniciar sesión y lo vuelve a levantar si se cae.", "El bot está detenido: vuelve cuando lo inicies desde Inicio o al iniciar sesión otra vez.")]
    public void Each_system_explains_autostart_in_one_line(UserConfigPlatform platform, string explanation, string paused) {
        SettingsViewModel.ExplainAutostart(platform).Should().Be(explanation);
        SettingsViewModel.PausedNote(platform).Should().Be(paused);
    }

    [Fact]
    public void The_PIN_is_managed_with_the_same_commands_as_the_terminal() {
        SettingsViewModel.ChangePinCommand.Should().Be("iaconector admin pin");
        SettingsViewModel.ResetPinCommand.Should().Be("iaconector admin pin --reset");
    }
}

public sealed class BotSettingsReaderTests {

    [Fact]
    public void It_reads_the_bot_owners_group_and_workspace_from_the_configuration() {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Telegram:BotToken"] = "123:abc",
            ["Telegram:BotUsername"] = "@MiConectorBot",
            ["Telegram:ForumChatId"] = "-1001",
            ["ChatAccess:Owners:0:Channel"] = "Telegram",
            ["ChatAccess:Owners:0:ExternalUserId"] = "5005",
            ["ChatAccess:Owners:0:DisplayName"] = "Erick",
            ["ChatAccess:Owners:1:Channel"] = "Telegram",
            ["ChatAccess:Owners:1:ExternalUserId"] = "6006",
            ["Herdr:AllowedRootPath"] = "C:\\repos",
            ["Herdr:WritableMode"] = "Names",
            ["Herdr:WritableSessionNames:0"] = "api",
            ["Herdr:Controller:Enabled"] = "true",
            ["Herdr:Controller:Name"] = "Hermes",
            ["Anthropic:ApiKey"] = "sk-ant"
        }).Build();

        var overview = BotSettingsReader.FromConfiguration("config.json", configuration);

        overview.BotUsername.Should().Be("MiConectorBot");
        overview.Owners.Should().Equal("Erick", "6006");
        overview.ForumChatId.Should().Be("-1001");
        overview.WorkspaceFolder.Should().Be("C:\\repos");
        overview.WritableSessions!.Names.Should().Equal("api");
        overview.AssistantName.Should().Be("Hermes");
        overview.HasAnthropicKey.Should().BeTrue();
        overview.IsComplete.Should().BeTrue();
        overview.MissingParts.Should().BeEmpty();
    }

    [Fact]
    public void Choosing_only_the_private_chat_settles_the_group_like_the_wizard_does() {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Telegram:BotToken"] = "123:abc",
            ["Telegram:Mode"] = "Private",
            ["ChatAccess:Owners:0:ExternalUserId"] = "5005",
            ["Herdr:AllowedRootPath"] = "C:/repos"
        }).Build();

        var overview = BotSettingsReader.FromConfiguration("config.json", configuration);

        overview.PrivateChatOnly.Should().BeTrue();
        overview.IsComplete.Should().BeTrue();
        overview.GroupText.Should().Be("Solo el chat privado");
    }

    [Fact]
    public void A_blank_group_or_no_owners_leave_the_setup_incomplete() {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> {
            ["Telegram:BotToken"] = "123:abc",
            ["Telegram:ForumChatId"] = "",
            ["Herdr:Controller:Enabled"] = "false"
        }).Build();

        var overview = BotSettingsReader.FromConfiguration("config.json", configuration);

        overview.IsComplete.Should().BeFalse();
        overview.MissingParts.Should().Equal("tu usuario como dueño", "el grupo con temas", "la carpeta de trabajo");
        overview.AssistantName.Should().BeNull();
        overview.WritableSessions.Should().BeNull();
    }
}

public sealed class PersonRowTests {

    [Theory]
    [InlineData("Ana Pérez", "AP")]
    [InlineData("Erick", "ER")]
    [InlineData("  luis   mora  soto ", "LS")]
    [InlineData("@anap", "AN")]
    [InlineData("", "?")]
    [InlineData(null, "?")]
    public void Initials_come_from_the_first_and_last_word(string? name, string expected) {
        PersonRow.InitialsOf(name).Should().Be(expected);
    }
}