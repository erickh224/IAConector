using IAConector.Application.Services.Hosting;
using IAConector.Domain.Tools;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace IAConector.Worker.Hosting;

internal static class BotLog {

    private const string OwnCodeNamespace = "IAConector";
    private const string StartupSource = "IAConector.Startup";
    private const string FileLineTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}";

    public static string Start() {
        var logPath = AppLogFile.DefaultPath();
        PrepareFolder(logPath);
        Log.Logger = CreateLogger(logPath);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => {
            Log.Fatal(e.ExceptionObject as Exception, "IAConector se cayó por un error no controlado.");
            Log.CloseAndFlush();
        };
        return logPath;
    }

    public static Serilog.ILogger Startup() {
        return Log.ForContext(Constants.SourceContextPropertyName, StartupSource);
    }

    private static void PrepareFolder(string logPath) {
        try {
            AppLogFile.PrepareDirectory(logPath);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            Console.Error.WriteLine($"No pude preparar la carpeta del log {Path.GetDirectoryName(logPath)}: {ex.Message}");
        }
    }

    private static Logger CreateLogger(string logPath) {
        return new LoggerConfiguration()
            .MinimumLevel.Warning()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Error)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Query", LogEventLevel.Error)
            .MinimumLevel.Override(OwnCodeNamespace, LogEventLevel.Information)
            .Enrich.FromLogContext()
            .Enrich.WithThreadId()
            .Enrich.WithMachineName()
            .Enrich.WithEnvironmentUserName()
            .WriteTo.Console()
            .WriteTo.File(logPath, fileSizeLimitBytes: AppLogFile.MaxFileBytes, rollOnFileSizeLimit: true, retainedFileCountLimit: AppLogFile.RetainedFiles, outputTemplate: FileLineTemplate)
            .Enrich.WithProperty("Application", ServiceInfo.SerilogApplicationName)
            .CreateLogger();
    }
}
