namespace IAConector.Application.Options;

public sealed class HerdrSessionsOptions {
    public const string SectionName = "Herdr";

    public bool Enabled { get; set; }

    public string AllowedRootPath { get; set; } = string.Empty;

    public int DefaultReadLines { get; set; } = 40;

    public int MaxReadLines { get; set; } = 200;

    public int MaxReadChars { get; set; } = 3500;

    public int RadarReadLines { get; set; } = 60;

    public int RadarTailLines { get; set; } = 6;

    public int RadarTailChars { get; set; } = 500;

    public List<string> WritableSessionNames { get; set; } = [];

    public int DelegationPollSeconds { get; set; } = 3;

    public int DelegationStartGraceSeconds { get; set; } = 20;

    public int DelegationTimeoutMinutes { get; set; } = 120;

    public int DelegationReadLines { get; set; } = 200;

    public int DelegationReplyChars { get; set; } = 3000;

    public int PermissionModeStepMilliseconds { get; set; } = 700;

    public string DelegationReplyHint { get; set; } = "Tu respuesta final se le reenvía al usuario por Telegram, en su teléfono: hazla breve y con viñetas; si usas una tabla, que tenga hasta 3 columnas y celdas concisas.";

    public bool ActivityNotificationsEnabled { get; set; } = true;

    public int ActivityPollSeconds { get; set; } = 30;

    public List<string> ActivityIgnoredSessionNames { get; set; } = [];

    public int ActivityReplyChars { get; set; } = 700;

    public bool AllowCreateSessions { get; set; }

    public string CreateSessionsWorkspaceId { get; set; } = string.Empty;
}
