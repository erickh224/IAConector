using System.Globalization;
using IAConector.Abstractions.Diagnostics;
using IAConector.Application.Services.Hosting;
using IAConector.Domain.Tools;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace IAConector.Worker.Hosting;

internal static class BotLog {

    private const string _ownCodeNamespace = "IAConector";
    private const string _startupSource = "IAConector.Startup";
    private const string _fileLineTemplate = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}";

    public static string Start(BotHealth health) {
        return StartWith(new LastErrorSink(health));
    }

    public static string StartSupervisor() {
        return StartWith(null);
    }

    private static string StartWith(ILogEventSink? lastError) {
        var logPath = AppLogFile.DefaultPath();
        PrepareFolder(logPath);
        Log.Logger = CreateLogger(logPath, lastError);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => {
            Log.Fatal(e.ExceptionObject as Exception, "IAConector se cayó por un error no controlado.");
            Log.CloseAndFlush();
        };
        return logPath;
    }

    public static Serilog.ILogger Startup() {
        return Log.ForContext(Constants.SourceContextPropertyName, _startupSource);
    }

    private static void PrepareFolder(string logPath) {
        try {
            AppLogFile.PrepareDirectory(logPath);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            Console.Error.WriteLine($"No pude preparar la carpeta del log {Path.GetDirectoryName(logPath)}: {ex.Message}");
        }
    }

    private static Logger CreateLogger(string logPath, ILogEventSink? lastError) {
        var configuration = new LoggerConfiguration()
            .MinimumLevel.Warning()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Error)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Query", LogEventLevel.Error)
            .MinimumLevel.Override(_ownCodeNamespace, LogEventLevel.Information)
            .Enrich.FromLogContext()
            .Enrich.WithThreadId()
            .Enrich.WithMachineName()
            .Enrich.WithEnvironmentUserName()
            .WriteTo.Console()
            .WriteTo.File(logPath, fileSizeLimitBytes: AppLogFile.MaxFileBytes, rollOnFileSizeLimit: true, retainedFileCountLimit: AppLogFile.RetainedFiles, outputTemplate: _fileLineTemplate, shared: true)
            .Enrich.WithProperty("Application", ServiceInfo.SerilogApplicationName);
        if(lastError != null) {
            configuration.WriteTo.Sink(lastError);
        }

        return configuration.CreateLogger();
    }

    private sealed class LastErrorSink(BotHealth health) : ILogEventSink {
        public void Emit(LogEvent logEvent) {
            if(logEvent.Level >= LogEventLevel.Error) {
                health.RecordError(logEvent.Timestamp, logEvent.RenderMessage(CultureInfo.InvariantCulture));
            }
        }
    }
}