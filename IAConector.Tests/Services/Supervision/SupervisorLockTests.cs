using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services.Supervision;

public sealed class SupervisorLockTests : IDisposable {

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "iaconector-supervisor-lock-tests", Guid.NewGuid().ToString("N"));

    private string InstanceLock => Path.Combine(_dir, "iaconector.lock");

    [Fact]
    public void The_supervisor_lock_lives_next_to_the_instance_lock_with_its_own_name() {
        SupervisorLock.PathFor(InstanceLock).Should().Be(Path.Combine(_dir, "iaconector-supervisor.lock"));
        SupervisorLock.PidPathFor(InstanceLock).Should().Be(Path.Combine(_dir, "iaconector-supervisor.pid"));
        SupervisorLock.PathFor(Path.Combine(_dir, "prueba.lock")).Should().Be(Path.Combine(_dir, "prueba-supervisor.lock"));
    }

    [Fact]
    public void Only_one_supervisor_per_data_folder_and_the_second_learns_who_has_it() {
        SupervisorLock.TryAcquire(InstanceLock, out var first, out _).Should().BeTrue();
        using(first) {
            SupervisorLock.TryAcquire(InstanceLock, out var second, out var owner).Should().BeFalse();

            second.Should().BeNull();
            owner.Should().Be(Environment.ProcessId);
            SupervisorLock.Find(InstanceLock).Should().Be(new RunningSupervisor(true, Environment.ProcessId));
            File.ReadAllText(SupervisorLock.PidPathFor(InstanceLock)).Should().Be(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        SupervisorLock.Find(InstanceLock).Should().Be(new RunningSupervisor(false, null));
    }

    [Fact]
    public void The_supervisor_lock_does_not_count_as_the_bot() {
        SupervisorLock.TryAcquire(InstanceLock, out var supervisor, out _).Should().BeTrue();
        using(supervisor) {
            BotServiceControl.FindRunningBot(InstanceLock).Should().Be(new RunningBot(false, null));
        }
    }

    public void Dispose() {
        try {
            Directory.Delete(_dir, recursive: true);
        } catch(DirectoryNotFoundException) {
        }
    }
}