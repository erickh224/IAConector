using System.Globalization;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;
using Serilog;

namespace IAConector.Worker.Hosting;

internal static class BotInstance {

    public static bool TryHoldLock(IConfiguration configuration, out SingleInstanceLock? heldLock) {
        heldLock = null;
        var options = configuration.GetSection(BotInstanceOptions.SectionName).Get<BotInstanceOptions>() ?? new BotInstanceOptions();
        if(!options.SingleInstance) {
            return true;
        }

        var lockPath = SingleInstanceLock.ResolvePath(options.InstanceLockPath);
        if(SingleInstanceLock.TryAcquire(lockPath, out heldLock, out var ownerPid)) {
            return true;
        }

        Log.Warning("Ya hay otra instancia de IAConector corriendo (PID {OwnerPid:l}). Esta sale con código {ExitCode} sin arrancar nada. Candado: {LockPath:l}",
            ownerPid?.ToString(CultureInfo.InvariantCulture) ?? "desconocido", SingleInstanceLock.AnotherInstanceExitCode, lockPath);
        return false;
    }
}
