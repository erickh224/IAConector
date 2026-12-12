using System.Security.Cryptography;
using System.Text;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.LocalAdmin;

public sealed class AdminSessions {

    public const int MaxOpen = 8;

    public const int MaxIdleMinutes = 240;

    public static readonly TimeSpan MaxLifetime = TimeSpan.FromHours(8);

    private const int _tokenBytes = 32;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Session> _sessions = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _idle;

    public AdminSessions(TimeProvider timeProvider, IOptions<LocalControlOptions> options) {
        _timeProvider = timeProvider;
        _idle = TimeSpan.FromMinutes(Math.Clamp(options.Value.SessionIdleMinutes, 1, MaxIdleMinutes));
    }

    public TimeSpan IdleTimeout => _idle;

    public int Count {
        get {
            lock(_gate) {
                return _sessions.Count;
            }
        }
    }

    public AdminSessionInfo Open(string pinStamp) {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(_tokenBytes)).ToLowerInvariant();
        var now = _timeProvider.GetUtcNow();
        var session = new Session(pinStamp, now, now + _idle);
        lock(_gate) {
            RemoveExpired(now);
            while(_sessions.Count >= MaxOpen) {
                _sessions.Remove(_sessions.MinBy(x => x.Value.CreatedAt).Key);
            }

            _sessions[KeyOf(token)] = session;
        }

        return new AdminSessionInfo(token, session.ExpiresAt, (int)_idle.TotalMinutes);
    }

    public bool Validate(string? token, string? currentPinStamp) {
        if(string.IsNullOrEmpty(token) || currentPinStamp == null) {
            return false;
        }

        var now = _timeProvider.GetUtcNow();
        var key = KeyOf(token);
        lock(_gate) {
            RemoveExpired(now);
            if(!_sessions.TryGetValue(key, out var session) || !string.Equals(session.PinStamp, currentPinStamp, StringComparison.Ordinal)) {
                return false;
            }

            var expiresAt = now + _idle;
            var limit = session.CreatedAt + MaxLifetime;
            _sessions[key] = session with { ExpiresAt = expiresAt < limit ? expiresAt : limit };
            return true;
        }
    }

    public bool End(string? token) {
        if(string.IsNullOrEmpty(token)) {
            return false;
        }

        lock(_gate) {
            return _sessions.Remove(KeyOf(token));
        }
    }

    public int DropOtherThan(string? currentPinStamp) {
        lock(_gate) {
            var stale = _sessions.Where(x => !string.Equals(x.Value.PinStamp, currentPinStamp, StringComparison.Ordinal)).Select(x => x.Key).ToList();
            foreach(var key in stale) {
                _sessions.Remove(key);
            }

            return stale.Count;
        }
    }

    private void RemoveExpired(DateTimeOffset now) {
        foreach(var key in _sessions.Where(x => x.Value.ExpiresAt <= now).Select(x => x.Key).ToList()) {
            _sessions.Remove(key);
        }
    }

    private static string KeyOf(string token) {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private sealed record Session(string PinStamp, DateTimeOffset CreatedAt, DateTimeOffset ExpiresAt);
}
