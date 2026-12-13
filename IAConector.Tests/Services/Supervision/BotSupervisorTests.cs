using System.ComponentModel;
using AwesomeAssertions;
using IAConector.Application.Services.Hosting;
using Microsoft.Extensions.Logging;

namespace IAConector.Tests.Services.Supervision;

public sealed class BotSupervisorTests {

    private readonly ManualTimeProvider _time = new();
    private readonly FakeLauncher _launcher;
    private readonly List<TimeSpan> _delays = [];
    private readonly RecordingLogger _logger = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Queue<bool> _lockHeld = new();
    private int _stopAfterDelays = int.MaxValue;

    public BotSupervisorTests() {
        _launcher = new FakeLauncher(_time);
    }

    [Fact]
    public async Task A_crashed_bot_is_started_again_after_the_backoff_delay() {
        _launcher.Exits.Enqueue((1, TimeSpan.FromMinutes(5)));
        _launcher.Exits.Enqueue((1, TimeSpan.FromSeconds(2)));
        _launcher.Exits.Enqueue((1, TimeSpan.FromSeconds(2)));
        _stopAfterDelays = 3;

        await Supervisor().RunAsync(_stop.Token);

        _launcher.Started.Should().Be(3);
        _delays.Select(d => d.TotalSeconds).Should().Equal(5, 10, 20);
        _logger.Messages.Should().Contain(m => m.Contains("terminó con código 1 después de 300 s. Lo vuelvo a arrancar en 5 s.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task While_another_bot_holds_the_lock_it_stands_by_and_checks_every_minute_without_launching() {
        _lockHeld.Enqueue(true);
        _lockHeld.Enqueue(true);
        _lockHeld.Enqueue(true);
        _launcher.Exits.Enqueue((0, TimeSpan.FromMinutes(2)));
        _stopAfterDelays = 4;

        await Supervisor().RunAsync(_stop.Token);

        _delays.Take(3).Should().AllBeEquivalentTo(TimeSpan.FromSeconds(60));
        _launcher.Started.Should().Be(1);
        _logger.Messages.Count(m => m.Contains("otro bot tiene el candado (PID 4242)", StringComparison.Ordinal)).Should().Be(1);
        _logger.Messages.Should().Contain(m => m.Contains("el candado quedó libre", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_child_that_exits_because_the_lock_is_held_puts_it_on_standby_instead_of_hammering() {
        _launcher.Exits.Enqueue((BotExitCodes.AnotherInstance, TimeSpan.FromMilliseconds(300)));
        _launcher.Exits.Enqueue((BotExitCodes.AnotherInstance, TimeSpan.FromMilliseconds(300)));
        _stopAfterDelays = 2;

        await Supervisor().RunAsync(_stop.Token);

        _delays.Should().Equal(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60));
        _launcher.Started.Should().Be(2);
    }

    [Fact]
    public async Task An_invalid_configuration_is_not_retried_faster_than_every_5_minutes() {
        _launcher.Exits.Enqueue((BotExitCodes.InvalidConfiguration, TimeSpan.FromSeconds(1)));
        _launcher.Exits.Enqueue((BotExitCodes.InvalidConfiguration, TimeSpan.FromSeconds(1)));
        _stopAfterDelays = 2;

        await Supervisor().RunAsync(_stop.Token);

        _delays.Should().Equal(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5));
        _logger.Messages.Should().Contain(m => m.Contains("la configuración no es válida", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Stopping_the_supervisor_stops_the_bot_and_never_starts_it_again() {
        _launcher.HangUntilKilled = true;

        var running = Supervisor().RunAsync(_stop.Token);
        _launcher.Started.Should().Be(1);
        await _stop.CancelAsync();
        await running;

        _launcher.Killed.Should().Be(1);
        _launcher.Started.Should().Be(1);
        _delays.Should().BeEmpty();
        _logger.Messages.Last().Should().Contain("no vuelvo a arrancar el bot");
    }

    [Fact]
    public async Task Stopping_it_while_waiting_to_relaunch_does_not_start_the_bot_again() {
        _launcher.Exits.Enqueue((1, TimeSpan.FromSeconds(1)));
        _stopAfterDelays = 1;

        await Supervisor().RunAsync(_stop.Token);

        _launcher.Started.Should().Be(1);
    }

    [Fact]
    public async Task A_launch_failure_is_logged_and_retried_with_the_backoff() {
        _launcher.FailNext = true;
        _launcher.Exits.Enqueue((0, TimeSpan.FromMinutes(3)));
        _stopAfterDelays = 2;

        await Supervisor().RunAsync(_stop.Token);

        _launcher.Started.Should().Be(1);
        _delays.Should().Equal(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(5));
        _logger.Messages.Should().Contain(m => m.Contains("no pude arrancar el bot", StringComparison.Ordinal));
    }

    private BotSupervisor Supervisor() {
        return new BotSupervisor(new BotSupervisorServices(_launcher, FindBot, _time, DelayAsync, _logger, TimeSpan.Zero));
    }

    private RunningBot FindBot() {
        return _lockHeld.TryDequeue(out var held) && held ? new RunningBot(true, 4242) : new RunningBot(false, null);
    }

    private Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) {
        _delays.Add(delay);
        _time.Advance(delay);
        if(_delays.Count >= _stopAfterDelays) {
            _stop.Cancel();
        }

        return Task.CompletedTask;
    }

    private sealed class FakeLauncher(ManualTimeProvider time) : IBotChildLauncher {

        public Queue<(int ExitCode, TimeSpan RunsFor)> Exits { get; } = new();

        public bool HangUntilKilled { get; set; }

        public bool FailNext { get; set; }

        public int Started { get; private set; }

        public int Killed { get; set; }

        public IBotChild Start() {
            if(FailNext) {
                FailNext = false;
                throw new Win32Exception("no existe");
            }

            Started++;
            return HangUntilKilled ? new HangingChild(this, 1000 + Started) : new ExitingChild(time, 1000 + Started, Exits.Dequeue());
        }
    }

    private sealed class ExitingChild(ManualTimeProvider time, int id, (int ExitCode, TimeSpan RunsFor) exit) : IBotChild {

        public int Id => id;

        public Task<int> WaitForExitAsync(CancellationToken cancellationToken) {
            time.Advance(exit.RunsFor);
            return Task.FromResult(exit.ExitCode);
        }

        public void Kill() {
        }

        public void Dispose() {
        }
    }

    private sealed class HangingChild(FakeLauncher launcher, int id) : IBotChild {

        private readonly TaskCompletionSource<int> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Id => id;

        public Task<int> WaitForExitAsync(CancellationToken cancellationToken) {
            return _exit.Task.WaitAsync(cancellationToken);
        }

        public void Kill() {
            launcher.Killed++;
            _exit.TrySetResult(-1);
        }

        public void Dispose() {
        }
    }

    private sealed class RecordingLogger : ILogger {

        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
            lock(Messages) {
                Messages.Add(formatter(state, exception));
            }
        }
    }
}