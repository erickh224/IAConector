using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class SingleInstanceLockTests : IDisposable {

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "iaconector-lock-tests", Guid.NewGuid().ToString("N"));

    private string LockPath => Path.Combine(_dir, "nested", "iaconector.lock");

    [Fact]
    public void First_acquire_creates_the_folder_and_takes_the_lock() {
        var acquired = SingleInstanceLock.TryAcquire(LockPath, out var instanceLock, out var ownerPid);
        using(instanceLock) {
            acquired.Should().BeTrue();
            instanceLock!.FilePath.Should().Be(Path.GetFullPath(LockPath));
            ownerPid.Should().Be(Environment.ProcessId);
            File.Exists(LockPath).Should().BeTrue();
        }
    }

    [Fact]
    public void Second_acquire_fails_while_the_first_is_held() {
        SingleInstanceLock.TryAcquire(LockPath, out var first, out _).Should().BeTrue();
        using(first) {
            var acquired = SingleInstanceLock.TryAcquire(LockPath, out var second, out _);

            acquired.Should().BeFalse();
            second.Should().BeNull();
        }
    }

    [Fact]
    public void Failed_acquire_reports_the_pid_written_by_the_holder_on_windows() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        SingleInstanceLock.TryAcquire(LockPath, out var first, out _).Should().BeTrue();
        using(first) {
            SingleInstanceLock.TryAcquire(LockPath, out _, out var ownerPid).Should().BeFalse();

            ownerPid.Should().Be(Environment.ProcessId);
        }
    }

    [Fact]
    public void Acquire_succeeds_again_after_the_holder_is_disposed() {
        SingleInstanceLock.TryAcquire(LockPath, out var first, out _).Should().BeTrue();
        first!.Dispose();

        var acquired = SingleInstanceLock.TryAcquire(LockPath, out var second, out _);
        using(second) {
            acquired.Should().BeTrue();
        }
    }

    [Fact]
    public void Holder_writes_pid_and_start_time_and_replaces_a_stale_content() {
        Directory.CreateDirectory(Path.GetDirectoryName(LockPath)!);
        File.WriteAllText(LockPath, "pid=999999\nstarted=2020-01-01T00:00:00.0000000+00:00\nleftover-from-an-older-and-longer-file\n");

        SingleInstanceLock.TryAcquire(LockPath, out var instanceLock, out _).Should().BeTrue();
        instanceLock!.Dispose();

        var lines = File.ReadAllLines(LockPath);
        lines.Should().HaveCount(2);
        lines[0].Should().Be($"pid={Environment.ProcessId}");
        lines[1].Should().StartWith("started=");
        DateTimeOffset.Parse(lines[1]["started=".Length..]).Should().BeCloseTo(DateTimeOffset.Now, TimeSpan.FromMinutes(1));
    }

    [Fact]
    public void Empty_path_resolves_under_local_app_data() {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        SingleInstanceLock.ResolvePath(" ").Should().Be(Path.Combine(localAppData, "IAConector", "iaconector.lock"));
    }

    [Fact]
    public void Relative_configured_path_resolves_under_local_app_data_and_not_the_current_directory() {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        SingleInstanceLock.ResolvePath("bot.lock").Should().Be(Path.Combine(localAppData, "IAConector", "bot.lock"));
        SingleInstanceLock.ResolvePath(Path.Combine("locks", "bot.lock")).Should().Be(Path.Combine(localAppData, "IAConector", "locks", "bot.lock"));
    }

    [Fact]
    public void Absolute_configured_path_is_kept() {
        var absolute = Path.Combine(_dir, "bot.lock");

        SingleInstanceLock.ResolvePath(absolute).Should().Be(absolute);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070020))]
    [InlineData(unchecked((int)0x80070021))]
    public void Sharing_or_lock_violation_means_another_instance_holds_the_lock_on_windows(int hResult) {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        SingleInstanceLock.IsHeldByAnotherProcess(new IOException("en uso", hResult)).Should().BeTrue();
    }

    [Theory]
    [InlineData(unchecked((int)0x80070015))]
    [InlineData(unchecked((int)0x8007045D))]
    [InlineData(unchecked((int)0x80070035))]
    public void Other_io_errors_are_not_taken_as_another_instance_on_windows(int hResult) {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        SingleInstanceLock.IsHeldByAnotherProcess(new IOException("unidad no disponible", hResult)).Should().BeFalse();
    }
    [Fact]
    public void Is_held_while_the_bot_has_the_lock_and_reports_its_pid_on_windows() {
        SingleInstanceLock.TryAcquire(LockPath, out var held, out _).Should().BeTrue();
        using(held) {
            SingleInstanceLock.IsHeld(LockPath, out var owner).Should().BeTrue();
            if(OperatingSystem.IsWindows()) {
                owner.Should().Be(Environment.ProcessId);
            }
        }

        SingleInstanceLock.IsHeld(LockPath, out var afterRelease).Should().BeFalse();
        afterRelease.Should().BeNull();
    }

    [Fact]
    public void A_missing_lock_file_is_not_held() {
        SingleInstanceLock.IsHeld(LockPath, out var owner).Should().BeFalse();
        owner.Should().BeNull();
    }

    public void Dispose() {
        if(Directory.Exists(_dir)) {
            Directory.Delete(_dir, true);
        }
    }
}
