using IAConector.Abstractions.Herdr;

namespace IAConector.Application.Modules.HerdrSessions;

/// <param name="WorkspaceLabel">Nombre del workspace en herdr; vacío si no tiene, null si herdr no lo pudo informar.</param>
public sealed record HerdrSession(int Number, HerdrAgent Agent, string TabLabel = "", bool Writable = false, string? WorkspaceLabel = "") {
    public string DisplayName => TabLabel.Length > 0 ? TabLabel : Agent.Name.Length > 0 ? Agent.Name : Agent.Title;

    /// <summary>Identidad de la sesión entre ciclos: la terminal; el pane solo si herdr no informa la terminal.</summary>
    public string Key => Agent.TerminalId.Length > 0 ? Agent.TerminalId : Agent.PaneId;
}

public sealed record HerdrSessionReading(HerdrSession Session, int Lines, string Text, bool Truncated);

public sealed record HerdrRadarEntry(HerdrSession Session, string? Recap, string Tail);
