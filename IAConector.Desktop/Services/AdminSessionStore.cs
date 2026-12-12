using IAConector.Abstractions.LocalControl;

namespace IAConector.Desktop.Services;

public sealed class AdminSessionStore {

    private readonly TimeProvider _time;
    private DateTimeOffset _expiresAt;
    private TimeSpan _idle;
    private DateTimeOffset _lastUse;

    public AdminSessionStore(TimeProvider time) {
        _time = time;
    }

    public string? Token { get; private set; }

    public bool IsOpen => Token != null;

    public TimeSpan? IdleTime => IsOpen ? _idle : null;

    public void Open(AdminSessionInfo session) {
        Token = session.Token;
        _expiresAt = session.ExpiresAt;
        _idle = TimeSpan.FromMinutes(Math.Max(1, session.IdleMinutes));
        _lastUse = _time.GetUtcNow();
    }

    public void Touch() {
        if(IsOpen) {
            _lastUse = _time.GetUtcNow();
        }
    }

    public bool HasLapsed() {
        if(!IsOpen) {
            return false;
        }

        var now = _time.GetUtcNow();
        return now >= _expiresAt || now - _lastUse >= _idle;
    }

    public string? Close() {
        var token = Token;
        Token = null;
        return token;
    }
}