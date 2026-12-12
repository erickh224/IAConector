using System.Text;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;

namespace IAConector.Worker.Commands;

internal static class ServiceCommand {

    public const string Status = "status";
    public const string Restart = "restart";
    public const string Stop = "stop";

    private const int _logLines = 15;

    public static async Task<int> RunAsync(string[] args) {
        Console.OutputEncoding = Encoding.UTF8;
        var userConfigPath = UserConfigFile.ResolvePath();
        var configuration = ClientConfiguration.Load(userConfigPath);
        var instance = configuration.GetSection(BotInstanceOptions.SectionName).Get<BotInstanceOptions>() ?? new BotInstanceOptions();
        var host = BotServiceControl.CurrentHost(Environment.ProcessPath ?? BotServiceControl.BotProcessName);
        var bot = BotServiceControl.FindRunningBot(SingleInstanceLock.ResolvePath(instance.InstanceLockPath));
        var autostart = await BotServiceControl.IsAutostartInstalledAsync(host);

        if(string.Equals(args[0], Status, StringComparison.OrdinalIgnoreCase)) {
            PrintStatus(userConfigPath, bot, autostart);
            return 0;
        }

        var action = string.Equals(args[0], Stop, StringComparison.OrdinalIgnoreCase) ? ServiceAction.Stop : ServiceAction.Restart;
        var steps = ServiceControlPlanner.Plan(action, host, autostart, bot.ProcessId);
        var dryRun = args.Skip(1).Any(a => string.Equals(a, "--dry-run", StringComparison.OrdinalIgnoreCase));
        if(steps.Count == 0) {
            Console.WriteLine(bot.Held
                ? "El bot está corriendo, pero no pude ver su PID: detenlo desde la terminal en que lo abriste."
                : "El bot no está corriendo y no hay arranque automático instalado: no hay nada que detener.");
            return bot.Held ? 1 : 0;
        }

        foreach(var step in steps) {
            Console.WriteLine($"{(dryRun ? "[dry-run] " : string.Empty)}{step.Description}{Describe(step)}");
            if(dryRun) {
                continue;
            }

            var outcome = await BotServiceControl.ExecuteAsync(step);
            if(!outcome.Succeeded) {
                if(outcome.Problem != null) {
                    Console.WriteLine($"  {outcome.Problem}");
                }

                return 1;
            }
        }

        if(!dryRun) {
            Console.WriteLine(action == ServiceAction.Stop
                ? StopNote(host.Platform, autostart)
                : $"Listo. El log sigue en {AppLogFile.Latest(AppLogFile.DefaultPath()) ?? AppLogFile.DefaultPath()}");
        }

        return 0;
    }

    private static string StopNote(UserConfigPlatform platform, bool autostart) {
        if(!autostart) {
            return "Listo: el bot quedó detenido. Arráncalo con «iaconector» o «iaconector restart».";
        }

        return platform == UserConfigPlatform.Windows
            ? "Listo: el bot quedó detenido y la tarea desactivada. Vuelve con «iaconector restart»."
            : "Listo: el bot quedó detenido hasta «iaconector restart» o hasta que vuelvas a iniciar sesión.";
    }

    private static string Describe(ServiceStep step) {
        return step switch {
            RunServiceStep run => $": {run.FileName} {string.Join(' ', run.Arguments)}",
            StartDetachedStep start => $": {start.FileName} {string.Join(' ', start.Arguments)}",
            _ => string.Empty
        };
    }

    private static void PrintStatus(string userConfigPath, RunningBot bot, bool autostart) {
        Console.WriteLine(AppVersion.Banner);
        Console.WriteLine($"Bot: {(bot.ProcessId is { } pid ? $"corriendo (PID {pid})" : bot.Held ? "corriendo (no pude ver su PID)" : "no está corriendo")}");
        Console.WriteLine($"Arranque automático: {(autostart ? "instalado" : "no instalado (instálalo con el instalador y -Autostart / --autostart)")}");
        Console.WriteLine($"Configuración: {userConfigPath}{(File.Exists(userConfigPath) ? string.Empty : " (no existe: corre «iaconector setup»)")}");
        var log = AppLogFile.Latest(AppLogFile.DefaultPath());
        if(log == null) {
            Console.WriteLine($"Log: {AppLogFile.DefaultPath()} (todavía vacío)");
            return;
        }

        Console.WriteLine($"Log: {log}");
        Console.WriteLine();
        try {
            foreach(var line in AppLogFile.Tail(log, _logLines)) {
                Console.WriteLine($"  {line}");
            }
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            Console.WriteLine($"  (no pude leerlo: {ex.Message})");
        }
    }
}
