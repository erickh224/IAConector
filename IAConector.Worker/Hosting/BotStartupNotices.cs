using IAConector.Application.Services.Hosting;
using Serilog;

namespace IAConector.Worker.Hosting;

internal static class BotStartupNotices {

    public static void LogStarting(this HostApplicationBuilder builder, string logPath) {
        BotLog.Startup().Information("{Banner:l} arrancando. Log: {LogPath:l}", AppVersion.Banner, logPath);
        var userConfigPath = UserConfigFile.ResolvePath();
        if(!File.Exists(userConfigPath) && !builder.Configuration.GetValue<bool>("Telegram:Enabled")) {
            Log.Warning("Telegram está apagado y no hay configuración de usuario en {UserConfigPath:l}. Para configurarlo, corre: IAConector setup", userConfigPath);
        }
    }
}
