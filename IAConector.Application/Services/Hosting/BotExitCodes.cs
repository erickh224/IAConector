namespace IAConector.Application.Services.Hosting;

public static class BotExitCodes {
    public const int AnotherInstance = SingleInstanceLock.AnotherInstanceExitCode;
    public const int InvalidConfiguration = 78;
}