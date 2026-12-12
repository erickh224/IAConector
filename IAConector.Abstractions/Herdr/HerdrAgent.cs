namespace IAConector.Abstractions.Herdr;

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
