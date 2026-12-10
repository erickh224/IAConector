using System.Globalization;

namespace IAConector.Infra.Telegram;

/// <summary>
/// El offset de getUpdates sobrevive al loop y al proceso: tras un reinicio no se vuelven a pedir los updates ya
/// entregados. Se guarda junto al id del bot (la parte del token antes de ':'): el offset de otro bot no sirve y,
/// si fuera más alto, haría saltarse updates. Si el archivo no se puede leer o escribir se sigue con el de memoria.
/// </summary>
public sealed class TelegramUpdateOffsetStore {

    public const string DefaultFileName = "telegram-offset";

    private readonly object _lock = new();
    private readonly string _path;
    private readonly Dictionary<string, long> _inMemory = new(StringComparer.Ordinal);

    public TelegramUpdateOffsetStore(string path) {
        _path = path;
    }

    public string FilePath => _path;

    /// <summary>Vacío: %LOCALAPPDATA%\IAConector\telegram-offset. Una ruta relativa se toma desde %LOCALAPPDATA%\IAConector.</summary>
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
            var fromMemory = _inMemory.GetValueOrDefault(botId);
            return Math.Max(fromMemory, ReadFile(botId));
        }
    }

    /// <summary>False si no se pudo escribir el archivo; el offset igual queda en memoria.</summary>
    public bool Save(string botId, long offset) {
        lock(_lock) {
            if(offset <= _inMemory.GetValueOrDefault(botId)) {
                return true;
            }

            _inMemory[botId] = offset;
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
                var temp = _path + ".tmp";
                File.WriteAllText(temp, $"{botId} {offset.ToString(CultureInfo.InvariantCulture)}");
                File.Move(temp, _path, overwrite: true);
                return true;
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                return false;
            }
        }
    }

    private long ReadFile(string botId) {
        try {
            if(!File.Exists(_path)) {
                return 0;
            }

            var parts = File.ReadAllText(_path).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            return parts.Length == 2
                && string.Equals(parts[0], botId, StringComparison.Ordinal)
                && long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var offset)
                ? offset
                : 0;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return 0;
        }
    }
}
