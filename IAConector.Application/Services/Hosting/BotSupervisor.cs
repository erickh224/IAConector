using System.ComponentModel;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Services.Hosting;

public interface IBotChild : IDisposable {
    int Id { get; }

    Task<int> WaitForExitAsync(CancellationToken cancellationToken);

    void Kill();
}

public interface IBotChildLauncher {
    IBotChild Start();
}

public sealed record BotSupervisorServices(IBotChildLauncher Launcher, Func<RunningBot> FindBot, TimeProvider Time, Func<TimeSpan, CancellationToken, Task> Delay, ILogger Logger, TimeSpan ShutdownGrace);

public sealed class BotSupervisor {

    private const int _launchFailedExitCode = -1;

    private readonly BotSupervisorServices _services;
    private readonly SupervisorBackoff _backoff = new();

    public BotSupervisor(BotSupervisorServices services) {
        _services = services;
    }

    private ILogger Logger => _services.Logger;

    public async Task RunAsync(CancellationToken cancellationToken) {
        Logger.LogInformation("Supervisor: vigilo el bot (supervisor PID {SupervisorPid}).", Environment.ProcessId);
        while(!cancellationToken.IsCancellationRequested) {
            if(!await WaitWhileAnotherInstanceRunsAsync(cancellationToken)) {
                break;
            }

            var wait = await RunChildOnceAsync(cancellationToken);
            if(wait == null || !await DelayAsync(wait.Delay, cancellationToken)) {
                break;
            }
        }

        Logger.LogInformation("Supervisor: terminé; no vuelvo a arrancar el bot.");
    }

    private async Task<SupervisorWait?> RunChildOnceAsync(CancellationToken cancellationToken) {
        IBotChild child;
        try {
            child = _services.Launcher.Start();
        } catch(Exception ex) when(ex is Win32Exception or InvalidOperationException or IOException) {
            var failed = _backoff.After(_launchFailedExitCode, TimeSpan.Zero);
            Logger.LogError(ex, "Supervisor: no pude arrancar el bot. Lo reintento en {DelaySeconds} s.", failed.Delay.TotalSeconds);
            return failed;
        }

        using(child) {
            var started = _services.Time.GetUtcNow();
            Logger.LogInformation("Supervisor: arranqué el bot (PID {BotPid}).", child.Id);
            int exitCode;
            try {
                exitCode = await child.WaitForExitAsync(cancellationToken);
            } catch(OperationCanceledException) {
                await StopChildAsync(child);
                return null;
            }

            var ranFor = _services.Time.GetUtcNow() - started;
            var wait = _backoff.After(exitCode, ranFor);
            LogExit(child.Id, exitCode, ranFor, wait);
            return wait;
        }
    }

    private void LogExit(int botPid, int exitCode, TimeSpan ranFor, SupervisorWait wait) {
        switch(wait.Reason) {
            case SupervisorWaitReason.AnotherInstance:
                Logger.LogWarning("Supervisor: el bot (PID {BotPid}) salió con código {ExitCode}: otro bot tiene el candado. Quedo en espera y reviso cada {DelaySeconds} s.",
                    botPid, exitCode, wait.Delay.TotalSeconds);
                break;
            case SupervisorWaitReason.InvalidConfiguration:
                Logger.LogError("Supervisor: el bot (PID {BotPid}) salió con código {ExitCode}: la configuración no es válida. Corrígela; mientras, lo reintento cada {DelayMinutes} min.",
                    botPid, exitCode, wait.Delay.TotalMinutes);
                break;
            default:
                Logger.LogWarning("Supervisor: el bot (PID {BotPid}) terminó con código {ExitCode} después de {RanSeconds} s. Lo vuelvo a arrancar en {DelaySeconds} s.",
                    botPid, exitCode, (long)ranFor.TotalSeconds, wait.Delay.TotalSeconds);
                break;
        }
    }

    private async Task<bool> WaitWhileAnotherInstanceRunsAsync(CancellationToken cancellationToken) {
        var announced = false;
        while(_services.FindBot() is { Held: true } other) {
            if(!announced) {
                Logger.LogWarning("Supervisor: otro bot tiene el candado (PID {OwnerPid}). Quedo en espera y reviso cada {DelaySeconds} s.",
                    other.ProcessId?.ToString(CultureInfo.InvariantCulture) ?? "desconocido", SupervisorBackoff.StandbyInterval.TotalSeconds);
                announced = true;
            }

            if(!await DelayAsync(SupervisorBackoff.StandbyInterval, cancellationToken)) {
                return false;
            }
        }

        if(announced) {
            Logger.LogInformation("Supervisor: el candado quedó libre; arranco el bot.");
        }

        return !cancellationToken.IsCancellationRequested;
    }

    private async Task StopChildAsync(IBotChild child) {
        using var grace = new CancellationTokenSource(_services.ShutdownGrace, _services.Time);
        try {
            await child.WaitForExitAsync(grace.Token);
        } catch(OperationCanceledException) {
            child.Kill();
        }

        Logger.LogInformation("Supervisor: me pidieron terminar; detuve el bot (PID {BotPid}).", child.Id);
    }

    private async Task<bool> DelayAsync(TimeSpan delay, CancellationToken cancellationToken) {
        try {
            await _services.Delay(delay, cancellationToken);
            return !cancellationToken.IsCancellationRequested;
        } catch(OperationCanceledException) {
            return false;
        }
    }
}