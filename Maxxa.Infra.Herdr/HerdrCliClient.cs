using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Maxxa.Infra.Herdr.Options;
using Maxxa.Shared.Abstractions.Herdr;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Maxxa.Infra.Herdr;

internal sealed class HerdrCliClient : IHerdrClient {

    private readonly IOptionsMonitor<HerdrClientOptions> _options;
    private readonly ILogger<HerdrCliClient> _logger;

    public HerdrCliClient(IOptionsMonitor<HerdrClientOptions> options, ILogger<HerdrCliClient> logger) {
        _options = options;
        _logger = logger;
    }

    public async Task<IReadOnlyList<HerdrAgent>> ListAgentsAsync(CancellationToken cancellationToken = default) {
        var output = await RunAsync(["agent", "list"], cancellationToken);
        return HerdrAgentListParser.Parse(output);
    }

    public Task<string> ReadAsync(string paneId, int lines, HerdrReadSource source, CancellationToken cancellationToken = default) {
        var sourceArgument = source == HerdrReadSource.Visible ? "visible" : "recent-unwrapped";
        return RunAsync(
            ["agent", "read", paneId, "--source", sourceArgument, "--lines", lines.ToString(CultureInfo.InvariantCulture), "--format", "text"],
            cancellationToken);
    }

    private async Task<string> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken) {
        var options = _options.CurrentValue;
        var startInfo = new ProcessStartInfo {
            FileName = options.ExecutablePath,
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
        try {
            process.Start();
        } catch(Win32Exception ex) {
            throw new InvalidOperationException($"No se encontró herdr en '{options.ExecutablePath}'.", ex);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));

        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
        try {
            await process.WaitForExitAsync(timeoutCts.Token);
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            TryKill(process);
            throw new InvalidOperationException($"herdr no respondió en {options.TimeoutSeconds}s.");
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        if(process.ExitCode != 0) {
            _logger.LogWarning("herdr {Command} terminó con código {ExitCode}: {Stderr}", string.Join(' ', arguments.Take(2)), process.ExitCode, stderr);
            throw new InvalidOperationException($"herdr terminó con código {process.ExitCode}: {stderr.Trim()}");
        }

        return stdout;
    }

    private static void TryKill(Process process) {
        try {
            if(!process.HasExited) {
                process.Kill(entireProcessTree: true);
            }
        } catch(InvalidOperationException) {
        }
    }
}
