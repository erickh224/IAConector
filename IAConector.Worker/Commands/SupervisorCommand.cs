using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;
using IAConector.Worker.Hosting;
using Serilog;
using Serilog.Extensions.Logging;

namespace IAConector.Worker.Commands;

internal static class SupervisorCommand {

    private static readonly TimeSpan _unixShutdownGrace = TimeSpan.FromSeconds(10);

    public static bool Matches(string[] args) {
        return args.Length > 0
            && string.Equals(args[0], AutostartDefinitions.RunCommand, StringComparison.OrdinalIgnoreCase)
            && args.Skip(1).Any(IsSupervisedFlag);
    }

    public static async Task<int> RunAsync(string[] args) {
        Console.OutputEncoding = Encoding.UTF8;
        var childArguments = args.Where(a => !IsSupervisedFlag(a)).ToArray();
        var logPath = BotLog.StartSupervisor();
        try {
            string instanceLockPath;
            try {
                instanceLockPath = InstanceLockPath(childArguments);
            } catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException) {
                Log.Fatal("Supervisor: no puedo leer la configuración: {Problem} Corrígela; salgo con código {ExitCode} sin arrancar el bot.", ex.Message, BotExitCodes.InvalidConfiguration);
                return BotExitCodes.InvalidConfiguration;
            }

            if(!SupervisorLock.TryAcquire(instanceLockPath, out var supervisorLock, out var owner)) {
                Log.Warning("Ya hay un supervisor de IAConector corriendo (PID {OwnerPid}). Este sale sin arrancar nada.", owner?.ToString(CultureInfo.InvariantCulture) ?? "desconocido");
                return BotExitCodes.AnotherInstance;
            }

            using(supervisorLock) {
                Console.WriteLine($"Supervisor de IAConector (PID {Environment.ProcessId}). El bot y este supervisor escriben en {logPath}. Ctrl+C lo detiene.");
                using var stopping = new CancellationTokenSource();
                using var interrupt = StopOn(stopping);
                using var loggerFactory = new SerilogLoggerFactory(Log.Logger);
                var supervisor = new BotSupervisor(new BotSupervisorServices(
                    new ProcessBotChildLauncher(childArguments),
                    () => BotServiceControl.FindRunningBot(instanceLockPath),
                    TimeProvider.System,
                    (delay, token) => Task.Delay(delay, TimeProvider.System, token),
                    loggerFactory.CreateLogger<BotSupervisor>(),
                    OperatingSystem.IsWindows() ? TimeSpan.Zero : _unixShutdownGrace));
                await supervisor.RunAsync(stopping.Token);
                return 0;
            }
        } finally {
            await Log.CloseAndFlushAsync();
        }
    }

    private static bool IsSupervisedFlag(string argument) {
        return string.Equals(argument, AutostartDefinitions.SupervisedFlag, StringComparison.OrdinalIgnoreCase);
    }

    private static string InstanceLockPath(string[] childArguments) {
        var configuration = new ConfigurationBuilder()
            .AddConfiguration(ClientConfiguration.Load(UserConfigFile.ResolvePath()))
            .AddCommandLine(childArguments)
            .Build();
        var options = configuration.GetSection(BotInstanceOptions.SectionName).Get<BotInstanceOptions>() ?? new BotInstanceOptions();
        return SingleInstanceLock.ResolvePath(options.InstanceLockPath);
    }

    private static IDisposable StopOn(CancellationTokenSource stopping) {
        Console.CancelKeyPress += (_, e) => {
            e.Cancel = true;
            stopping.Cancel();
        };
        return PosixSignalRegistration.Create(PosixSignal.SIGTERM, context => {
            context.Cancel = true;
            stopping.Cancel();
        });
    }

    private sealed class ProcessBotChildLauncher(string[] arguments) : IBotChildLauncher {

        public IBotChild Start() {
            var (fileName, prefix) = SelfInvocation();
            var info = new ProcessStartInfo(fileName) {
                UseShellExecute = false,
                CreateNoWindow = OperatingSystem.IsWindows(),
                WorkingDirectory = Directory.GetCurrentDirectory()
            };
            foreach(var argument in prefix.Concat(arguments)) {
                info.ArgumentList.Add(argument);
            }

            var process = Process.Start(info) ?? throw new InvalidOperationException($"No pude arrancar {fileName}.");
            return new ProcessBotChild(process);
        }

        private static (string FileName, string[] Prefix) SelfInvocation() {
            var processPath = Environment.ProcessPath ?? throw new InvalidOperationException("No sé dónde está el ejecutable de IAConector.");
            if(string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase)) {
                return (processPath, [typeof(SupervisorCommand).Assembly.Location]);
            }

            return (processPath, []);
        }
    }

    private sealed class ProcessBotChild(Process process) : IBotChild {

        public int Id => process.Id;

        public async Task<int> WaitForExitAsync(CancellationToken cancellationToken) {
            await process.WaitForExitAsync(cancellationToken);
            return process.ExitCode;
        }

        public void Kill() {
            try {
                process.Kill(entireProcessTree: true);
            } catch(InvalidOperationException) {
                return;
            }
        }

        public void Dispose() {
            process.Dispose();
        }
    }
}