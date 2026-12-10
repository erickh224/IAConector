namespace IAConector.Application.Modules.HerdrSessions;

public static class HerdrActivityButtons {
    public const string Prefix = "ha:";
    public const string ViewAction = "v";
}

public sealed record HerdrActivityButtonOutcome(string Ack, string? Reply);

internal enum HerdrActivityKind {
    Finished,
    WaitingInput
}

internal sealed record HerdrActivityEvent(HerdrActivityKind Kind, HerdrSession Session);
