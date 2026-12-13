namespace IAConector.Application.Services.Hosting;

public enum SupervisorWaitReason {
    Exited,
    AnotherInstance,
    InvalidConfiguration
}

public sealed record SupervisorWait(SupervisorWaitReason Reason, TimeSpan Delay);

public sealed class SupervisorBackoff {

    public static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan StableRun = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan StandbyInterval = TimeSpan.FromSeconds(60);

    private TimeSpan _delay = InitialDelay;

    public SupervisorWait After(int exitCode, TimeSpan ranFor) {
        switch(exitCode) {
            case BotExitCodes.AnotherInstance:
                _delay = InitialDelay;
                return new SupervisorWait(SupervisorWaitReason.AnotherInstance, StandbyInterval);
            case BotExitCodes.InvalidConfiguration:
                _delay = MaxDelay;
                return new SupervisorWait(SupervisorWaitReason.InvalidConfiguration, MaxDelay);
            default:
                _delay = ranFor >= StableRun ? InitialDelay : Shortest(_delay * 2, MaxDelay);
                return new SupervisorWait(SupervisorWaitReason.Exited, _delay);
        }
    }

    private static TimeSpan Shortest(TimeSpan first, TimeSpan second) {
        return first < second ? first : second;
    }
}