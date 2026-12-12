using System.ComponentModel;
using AwesomeAssertions;
using IAConector.Infra.Herdr;

namespace IAConector.Tests.Infra.Herdr;

public class HerdrProcessRunnerTests {

    private static readonly string _cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");

    [Fact]
    public async Task Run_ReturnsExitCodeAndBothOutputs() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        var result = await new HerdrProcessRunner().RunAsync(_cmd, ["/c", "echo salida& echo falla 1>&2& exit 4"], TimeSpan.FromSeconds(10), CancellationToken.None);

        result.ExitCode.Should().Be(4);
        result.Stdout.Trim().Should().Be("salida");
        result.Stderr.Trim().Should().Be("falla");
    }

    [Fact]
    public async Task Run_PastTheTimeout_RaisesTimeoutException() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        var act = () => new HerdrProcessRunner().RunAsync(_cmd, ["/c", "ping -n 30 127.0.0.1 >nul"], TimeSpan.FromMilliseconds(300), CancellationToken.None);

        await act.Should().ThrowAsync<TimeoutException>();
    }

    [Fact]
    public async Task Run_CancelledByTheCaller_RaisesOperationCanceled() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        var act = () => new HerdrProcessRunner().RunAsync(_cmd, ["/c", "ping -n 30 127.0.0.1 >nul"], TimeSpan.FromSeconds(30), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Run_WithMissingExecutable_RaisesWin32Exception() {
        var act = () => new HerdrProcessRunner().RunAsync("herdr-que-no-existe-xyz", ["agent", "list"], TimeSpan.FromSeconds(5), CancellationToken.None);

        await act.Should().ThrowAsync<Win32Exception>();
    }
}
