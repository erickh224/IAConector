using System.Diagnostics;
using System.Text;

namespace IAConector.Infra.Herdr;

internal sealed record HerdrProcessResult(int ExitCode, string Stdout, string Stderr);

internal interface IHerdrProcessRunner {
    /// <summary>Lanza herdr con ArgumentList. Si se pasa el plazo lanza TimeoutException; si no encuentra el ejecutable, Win32Exception.</summary>
    Task<HerdrProcessResult> RunAsync(string executablePath, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken);
}

internal sealed class HerdrProcessRunner : IHerdrProcessRunner {

    public async Task<HerdrProcessResult> RunAsync(string executablePath, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) {
        var startInfo = new ProcessStartInfo {
            FileName = executablePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach(var argument in arguments) {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        process.Start();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
        try {
            await process.WaitForExitAsync(timeoutCts.Token);
            return new HerdrProcessResult(process.ExitCode, await stdoutTask, await stderrTask);
        } catch(OperationCanceledException) {
            TryKill(process);
            if(cancellationToken.IsCancellationRequested) {
                throw;
            }

            throw new TimeoutException();
        }
    }

    private static void TryKill(Process process) {
        try {
            if(!process.HasExited) {
                process.Kill(entireProcessTree: true);
            }
        } catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception) {
        }
    }
}
