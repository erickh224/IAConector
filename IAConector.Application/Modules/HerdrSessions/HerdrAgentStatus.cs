namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Estados que herdr informa de un agente. Entre herramienta y herramienta un agente pasa un instante por idle:
/// done e idle solo cuentan como "terminó" cuando se sostienen <see cref="SettleTime"/>.
/// </summary>
internal static class HerdrAgentStatus {
    public const string Working = "working";
    public const string Blocked = "blocked";
    public const string Done = "done";
    public const string Idle = "idle";

    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(8);

    public static bool IsBusy(string status) {
        return status is Working or Blocked;
    }

    /// <summary>Uno de los cuatro estados; uno desconocido cuenta como idle.</summary>
    public static string Normalize(string status) {
        return status.Trim().ToLowerInvariant() switch {
            Working => Working,
            Blocked => Blocked,
            Done => Done,
            _ => Idle
        };
    }
}
