using System.ComponentModel;
using System.Diagnostics;
using IAConector.Application.Services.Hosting;

namespace IAConector.Desktop.Services;

public sealed record ToolInstallPlan(string Tool, string DisplayName, string FileName, IReadOnlyList<string> Arguments, string CommandLine, string SourceUrl);

public static class ToolInstallPlans {

    public const string Herdr = "herdr";
    public const string Claude = "claude";
    public const string ClaudeDocsUrl = "https://code.claude.com/docs/en/setup";
    public const string HerdrDocsUrl = "https://herdr.dev/tui/docs/install/";
    private const string _claudeWindows = "irm https://claude.ai/install.ps1 | iex";
    private const string _herdrWindows = "irm https://herdr.dev/install.ps1 | iex";
    private const string _claudeUnix = "curl -fsSL https://claude.ai/install.sh | bash";
    private const string _herdrUnix = "curl -fsSL https://herdr.dev/install.sh | sh";

    public static string DisplayName(string tool) {
        return tool == Claude ? "Claude Code" : tool;
    }

    public static string? DocsUrl(string tool) {
        return tool switch {
            Claude => ClaudeDocsUrl,
            Herdr => HerdrDocsUrl,
            _ => null
        };
    }

    public static ToolInstallPlan? For(string tool, UserConfigPlatform platform, string systemDirectory) {
        if(DocsUrl(tool) is not { } docs) {
            return null;
        }

        var name = DisplayName(tool);
        if(platform == UserConfigPlatform.Windows) {
            var powershell = Path.Combine(systemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
            return tool == Claude
                ? new ToolInstallPlan(tool, name, powershell, ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", _claudeWindows],
                    $"powershell -NoProfile -ExecutionPolicy Bypass -Command \"{_claudeWindows}\"", docs)
                : new ToolInstallPlan(tool, name, powershell, ["-ExecutionPolicy", "Bypass", "-c", _herdrWindows], $"powershell -ExecutionPolicy Bypass -c \"{_herdrWindows}\"", docs);
        }

        var script = tool == Claude ? _claudeUnix : _herdrUnix;
        return new ToolInstallPlan(tool, name, "/bin/sh", ["-c", script], script, docs);
    }

    public static ToolInstallPlan? ForCurrentSystem(string tool) {
        return For(tool, UserConfigFile.CurrentPlatform, Environment.SystemDirectory);
    }
}

public interface IToolInstallRunner {
    Task<CommandResult> RunAsync(ToolInstallPlan plan, CancellationToken cancellationToken = default);
}

internal sealed class ToolInstallRunner : IToolInstallRunner {

    private static readonly TimeSpan _defaultTimeout = TimeSpan.FromMinutes(10);
    private readonly TimeSpan _timeout;

    public ToolInstallRunner() : this(_defaultTimeout) {
    }

    internal ToolInstallRunner(TimeSpan timeout) {
        _timeout = timeout;
    }

    public async Task<CommandResult> RunAsync(ToolInstallPlan plan, CancellationToken cancellationToken = default) {
        var info = new ProcessStartInfo(plan.FileName, plan.Arguments) {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        Process? process;
        try {
            process = Process.Start(info);
        } catch(Win32Exception ex) {
            return new CommandResult(-1, $"No pude ejecutar {plan.FileName}: {ex.Message}");
        }

        if(process == null) {
            return new CommandResult(-1, $"No pude ejecutar {plan.FileName}.");
        }

        using(process) {
            try {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(_timeout);
                var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                RefreshPath();
                return new CommandResult(process.ExitCode, (await stdout) + (await stderr));
            } catch(OperationCanceledException) {
                Stop(process);
                if(cancellationToken.IsCancellationRequested) {
                    throw;
                }

                return new CommandResult(-1, $"La instalación no terminó en {_timeout.TotalMinutes:0.#} minutos: la detuve.");
            }
        }
    }

    private static void Stop(Process process) {
        try {
            process.Kill(entireProcessTree: true);
        } catch(Exception ex) when(ex is InvalidOperationException or Win32Exception or NotSupportedException) {
            return;
        }
    }

    private static void RefreshPath() {
        if(!OperatingSystem.IsWindows()) {
            return;
        }

        var current = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var merged = ToolPath.Merge(current, Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User), Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine));
        Environment.SetEnvironmentVariable("PATH", merged);
    }
}

public static class ToolPath {

    public static string Merge(string current, params string?[] additions) {
        var entries = current.Split(';', StringSplitOptions.RemoveEmptyEntries).ToList();
        foreach(var addition in additions) {
            foreach(var entry in (addition ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries)) {
                if(!entries.Contains(entry, StringComparer.OrdinalIgnoreCase)) {
                    entries.Add(entry);
                }
            }
        }

        return string.Join(';', entries);
    }
}