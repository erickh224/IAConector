using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using IAConector.Infra.Herdr.Options;
using IAConector.Abstractions.Herdr;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Herdr;

internal sealed class HerdrCliClient : IHerdrClient {

    private const int AgentStartTimeoutSeconds = 75;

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

    public async Task<IReadOnlyList<HerdrTab>> ListTabsAsync(CancellationToken cancellationToken = default) {
        var output = await RunAsync(["tab", "list"], cancellationToken);
        return HerdrAgentListParser.ParseTabs(output);
    }

    public async Task<IReadOnlyList<HerdrWorkspace>> ListWorkspacesAsync(CancellationToken cancellationToken = default) {
        var output = await RunAsync(["workspace", "list"], cancellationToken);
        return HerdrAgentListParser.ParseWorkspaces(output);
    }

    public async Task PromptAsync(string paneId, string text, CancellationToken cancellationToken = default) {
        var safeText = text.TrimStart().StartsWith('-') ? $"Instrucción: {text.Trim()}" : text.Trim();
        await RunAsync(["agent", "prompt", paneId, safeText], cancellationToken);
    }

    public async Task SendKeysAsync(string paneId, IReadOnlyList<string> keys, CancellationToken cancellationToken = default) {
        await RunAsync(["agent", "send-keys", paneId, .. keys], cancellationToken);
    }

    public async Task<string> CreateTabAsync(string workspaceId, string cwd, string label, CancellationToken cancellationToken = default) {
        var output = await RunAsync(["tab", "create", "--workspace", workspaceId, "--cwd", cwd, "--label", label, "--no-focus"], cancellationToken);
        return HerdrAgentListParser.ParseCreatedRootPaneId(output);
    }

    public async Task StartAgentAsync(string paneId, string name, CancellationToken cancellationToken = default) {
        await RunAsync(["agent", "start", name, "--kind", "claude", "--pane", paneId, "--timeout", "60000"], cancellationToken, AgentStartTimeoutSeconds);
    }

    public async Task CloseTabAsync(string tabId, CancellationToken cancellationToken = default) {
        await RunAsync(["tab", "close", tabId], cancellationToken);
    }

    private async Task<string> RunAsync(IReadOnlyList<string> arguments, CancellationToken cancellationToken, int? timeoutSeconds = null) {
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
        var effectiveTimeout = timeoutSeconds ?? options.TimeoutSeconds;
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(effectiveTimeout));

        var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
        try {
            await process.WaitForExitAsync(timeoutCts.Token);
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            TryKill(process);
            throw new InvalidOperationException($"herdr no respondió en {effectiveTimeout}s.");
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
