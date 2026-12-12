using System.Globalization;

namespace IAConector.Infra.Telegram;

public sealed class TelegramUpdateOffsetStore {

    public const string DefaultFileName = "telegram-offset";

    public static readonly TimeSpan MaxAge = TimeSpan.FromHours(24);

    private readonly object _lock = new();
    private readonly string _path;
    private readonly TimeProvider _timeProvider;
    private readonly Dictionary<string, SavedOffset> _inMemory = new(StringComparer.Ordinal);

    public TelegramUpdateOffsetStore(string path, TimeProvider? timeProvider = null) {
        _path = path;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public string FilePath => _path;

    public static string ResolvePath(string? configuredPath) {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var directory = Path.Combine(string.IsNullOrEmpty(localAppData) ? Path.GetTempPath() : localAppData, "IAConector");
        if(string.IsNullOrWhiteSpace(configuredPath)) {
            return Path.Combine(directory, DefaultFileName);
        }

        return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configuredPath), directory);
    }

    public static string BotIdOf(string botToken) {
        var separator = botToken.IndexOf(':');
        return separator > 0 ? botToken[..separator] : botToken;
    }

    public long Load(string botId) {
        lock(_lock) {
            if(!_inMemory.TryGetValue(botId, out var saved)) {
                saved = ReadFile(botId);
                if(saved != null) {
                    _inMemory[botId] = saved;
                }
            }

            return saved != null && _timeProvider.GetUtcNow() - saved.SavedAt <= MaxAge ? saved.Offset : 0;
        }
    }

    public bool Save(string botId, long offset) {
        lock(_lock) {
            var now = _timeProvider.GetUtcNow();
            _inMemory[botId] = new SavedOffset(offset, now);
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                var temp = _path + ".tmp";
                File.WriteAllText(temp, string.Join(' ', botId,
                    offset.ToString(CultureInfo.InvariantCulture), now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
                File.Move(temp, _path, overwrite: true);
                return true;
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                return false;
            }
        }
    }

    private SavedOffset? ReadFile(string botId) {
        try {
            if(!File.Exists(_path)) {
                return null;
            }

            var parts = File.ReadAllText(_path).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return parts.Length == 3
                && string.Equals(parts[0], botId, StringComparison.Ordinal)
                && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var offset)
                && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var savedAt)
                ? new SavedOffset(offset, DateTimeOffset.FromUnixTimeSeconds(savedAt))
                : null;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentOutOfRangeException) {
            return null;
        }
    }

    private sealed record SavedOffset(long Offset, DateTimeOffset SavedAt);
}
