namespace IAConector.Abstractions.Herdr;

/// <param name="TerminalId">Identidad estable de la terminal. El pane_id es posicional y herdr lo recicla al cerrar una pestaña.</param>
/// <param name="AgentSessionId">Id de la sesión del agente (en Claude Code, el nombre de su transcript .jsonl); vacío si herdr no lo informa.</param>
public sealed record HerdrAgent(
    string PaneId,
    string WorkspaceId,
    string TabId,
    string Agent,
    string Status,
    string Title,
    string Cwd,
    bool Focused,
    string Name = "",
    long StateSeq = 0,
    string TerminalId = "",
    string AgentSessionId = "");
