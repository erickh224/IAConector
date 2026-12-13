namespace IAConector.Application.Modules.SessionTopics;

internal sealed class SessionConversationScope {

    private readonly string _paneId;
    private readonly string _terminalId;
    private readonly string _name;
    private readonly int? _number;
    private readonly bool _closed;

    public SessionConversationScope(string paneId, string terminalId, string name, int? number, bool closed = false) {
        _paneId = paneId;
        _terminalId = terminalId;
        _name = name;
        _number = closed ? null : number;
        _closed = closed;
    }

    public string PaneId => _paneId;

    public string TerminalId => _terminalId;

    public string Name => _name;

    public int? Number => _number;

    public bool IsClosed => _closed;

    public string Selector => _terminalId.Length > 0 ? _terminalId : _paneId;
}