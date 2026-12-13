using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class AutostartCliTests {

    private static readonly ServiceHost _windows = new(UserConfigPlatform.Windows, @"C:\Windows\System32", @"C:\Users\Ana Pérez\AppData\Local\Programs\IAConector\iaconector.exe", string.Empty);

    private readonly FakeCommands _commands = new();
    private readonly List<ServiceStep> _executed = [];
    private readonly StringWriter _output = new();

    [Fact]
    public async Task On_with_dry_run_prints_the_steps_and_the_task_definition_without_touching_the_scheduler() {
        var exit = await RunAsync("autostart", "on", "--dry-run");

        exit.Should().Be(0);
        _executed.Should().BeEmpty();
        _commands.Calls.Should().Equal(@"C:\Windows\System32\schtasks.exe /Query /TN IAConector-app /XML");
        var lines = Lines();
        lines.Should().Contain(@"[dry-run] Escribo la definición de la tarea IAConector-app: C:\Temp\iaconector-autostart.xml");
        lines.Should().Contain(@"[dry-run] Registro la tarea IAConector-app (si ya estaba, la reemplazo): C:\Windows\System32\schtasks.exe /Create /TN IAConector-app /XML C:\Temp\iaconector-autostart.xml /F");
        lines.Should().Contain(@"[dry-run] Arranco la tarea IAConector-app: C:\Windows\System32\schtasks.exe /Run /TN IAConector-app");
        lines.Should().Contain(@"          <Arguments>--headless &quot;C:\Users\Ana Pérez\AppData\Local\Programs\IAConector\iaconector.exe&quot; run --supervised</Arguments>");
        lines.Should().NotContain(l => l.StartsWith("Listo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task On_runs_each_step_and_confirms() {
        var exit = await RunAsync("autostart", "on");

        exit.Should().Be(0);
        AutostartPlannerTests.Commands(_executed).Should().HaveCount(4);
        Lines().Last().Should().StartWith("Listo: arranque automático activado.");
    }

    [Fact]
    public async Task A_failed_step_stops_there_and_explains_why() {
        var exit = await RunAsync(step => step is RunServiceStep ? ServiceStepOutcome.Failed("Acceso denegado.") : ServiceStepOutcome.Done, "autostart", "on");

        exit.Should().Be(1);
        _executed.Should().HaveCount(2);
        Lines().Last().Should().Be("  Acceso denegado.");
    }

    [Fact]
    public async Task Status_says_whether_it_is_on_paused_or_off_and_shows_the_supervisor() {
        _commands.Query = new CommandResult(0, PausedTask());

        await RunAsync(request => request with { SupervisorProcessId = 4100 }, "autostart", "status");

        Lines().Should().Equal(
            "Arranque automático: en pausa: «iaconector stop» desactivó la tarea IAConector-app del Programador de tareas; vuelve con «iaconector restart»",
            "Supervisor: corriendo (PID 4100)");
    }

    [Fact]
    public async Task Status_points_to_the_command_when_it_is_off_and_flags_an_old_task() {
        await RunAsync("autostart", "status");
        Lines()[0].Should().Be("Arranque automático: apagado (actívalo con «iaconector autostart on»)");

        _output.GetStringBuilder().Clear();
        _commands.Query = new CommandResult(0, PausedTask().Replace("<Enabled>false</Enabled>", string.Empty, StringComparison.Ordinal).Replace(" run --supervised", string.Empty, StringComparison.Ordinal));
        await RunAsync("autostart", "status");
        Lines().Should().Equal(
            "Arranque automático: activado (tarea IAConector-app del Programador de tareas)",
            "  La tarea es de una versión anterior y no usa el supervisor: actualízala con «iaconector autostart on».",
            "Supervisor: no está corriendo");
    }

    [Fact]
    public async Task Off_when_nothing_is_installed_does_nothing() {
        var exit = await RunAsync("autostart", "off");

        exit.Should().Be(0);
        _executed.Should().BeEmpty();
        Lines().Should().Equal("El arranque automático no está activado: no hay nada que apagar.");
    }

    [Fact]
    public async Task Off_with_dry_run_shows_that_only_the_supervisor_is_ended() {
        _commands.Query = new CommandResult(0, PausedTask());

        await RunAsync(request => request with { BotProcessId = 4242, SupervisorProcessId = 4100 }, "autostart", "off", "--dry-run");

        Lines().Should().Equal(
            @"[dry-run] Borro la tarea IAConector-app: C:\Windows\System32\schtasks.exe /Delete /TN IAConector-app /F",
            "[dry-run] Termino el supervisor (PID 4100); el bot sigue corriendo");
    }

    [Theory]
    [InlineData("autostart")]
    [InlineData("autostart", "maybe")]
    [InlineData("autostart", "on", "--now")]
    public async Task Anything_else_prints_the_usage(params string[] args) {
        (await RunAsync(args)).Should().Be(2);
        Lines().Should().Equal(AutostartCli.Usage);
    }

    [Fact]
    public async Task It_refuses_to_register_a_program_that_is_not_iaconector() {
        var exit = await RunAsync(request => request with { Host = _windows with { ExecutablePath = @"C:\Program Files\dotnet\dotnet.exe" } }, "autostart", "on");

        exit.Should().Be(1);
        _executed.Should().BeEmpty();
        Lines().Single().Should().StartWith(@"No puedo activarlo desde C:\Program Files\dotnet\dotnet.exe");
    }

    [Fact]
    public async Task A_bot_with_its_own_data_folder_cannot_take_over_the_single_autostart() {
        var exit = await RunAsync(request => request with { CustomInstanceLock = @"C:\Temp\prueba\iaconector.lock" }, "autostart", "off");

        exit.Should().Be(1);
        _executed.Should().BeEmpty();
        Lines().Single().Should().StartWith(@"Este bot usa otra carpeta de datos (candado C:\Temp\prueba\iaconector.lock).");
    }

    private Task<int> RunAsync(params string[] args) {
        return RunAsync(request => request, _ => ServiceStepOutcome.Done, args);
    }

    private Task<int> RunAsync(Func<ServiceStep, ServiceStepOutcome> outcome, params string[] args) {
        return RunAsync(request => request, outcome, args);
    }

    private Task<int> RunAsync(Func<AutostartRequest, AutostartRequest> arrange, params string[] args) {
        return RunAsync(arrange, _ => ServiceStepOutcome.Done, args);
    }

    private Task<int> RunAsync(Func<AutostartRequest, AutostartRequest> arrange, Func<ServiceStep, ServiceStepOutcome> outcome, string[] args) {
        var request = arrange(new AutostartRequest(_windows, "S-1-5-21-9", new DateTime(2026, 12, 13, 9, 30, 0), string.Empty, @"C:\Temp\iaconector-autostart.xml"));
        var context = new AutostartCliContext(request, _commands, step => {
            _executed.Add(step);
            return Task.FromResult(outcome(step));
        });
        return AutostartCli.RunAsync(args, context, _output);
    }

    private List<string> Lines() {
        return _output.ToString().ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').ToList();
    }

    private static string PausedTask() {
        return AutostartDefinitions.WindowsTaskXml(new WindowsTaskDefinition(_windows.ExecutablePath, _windows.SystemDirectory, "S-1", new DateTime(2026, 12, 13)))
            .Replace("<ExecutionTimeLimit>", "<Enabled>false</Enabled><ExecutionTimeLimit>", StringComparison.Ordinal);
    }

    private sealed class FakeCommands : ISystemCommands {

        public CommandResult Query { get; set; } = new(1, "ERROR: no existe.");

        public List<string> Calls { get; } = [];

        public Task<CommandResult> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) {
            Calls.Add(string.Join(' ', [fileName, .. arguments]));
            return Task.FromResult(Query);
        }
    }
}