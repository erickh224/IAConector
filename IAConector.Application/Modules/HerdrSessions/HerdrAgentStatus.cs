namespace IAConector.Application.Modules.HerdrSessions;

internal static class HerdrAgentStatus {
    public const string Working = "working";
    public const string Blocked = "blocked";
    public const string Done = "done";
    public const string Idle = "idle";

    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(8);

    public static bool IsBusy(string status) {
        return status is Working or Blocked;
    }

    public static string Normalize(string status) {
        return status.Trim().ToLowerInvariant() switch {
            Working => Working,
            Blocked => Blocked,
            Done => Done,
            _ => Idle
        };
    }
}
