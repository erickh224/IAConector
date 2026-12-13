using System.ComponentModel;
using System.Diagnostics;

namespace IAConector.Application.Services.Hosting;

public sealed record CommandResult(int ExitCode, string Output);

public interface ISystemCommands {
    Task<CommandResult> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default);
}

public sealed class SystemCommands : ISystemCommands {

    private static readonly TimeSpan _commandTimeout = TimeSpan.FromSeconds(30);

    public static SystemCommands Instance { get; } = new();

    public async Task<CommandResult> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken cancellationToken = default) {
        var info = new ProcessStartInfo(fileName, arguments) {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        try {
            using var process = Process.Start(info);
            if(process == null) {
                return new CommandResult(-1, $"No pude ejecutar {fileName}.");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(_commandTimeout);
            var stdout = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var stderr = process.StandardError.ReadToEndAsync(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
            return new CommandResult(process.ExitCode, (await stdout) + (await stderr));
        } catch(Win32Exception ex) {
            return new CommandResult(-1, $"No pude ejecutar {fileName}: {ex.Message}");
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            return new CommandResult(-1, $"{fileName} no terminó en {_commandTimeout.TotalSeconds} s.");
        }
    }
}