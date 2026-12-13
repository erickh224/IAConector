using System.Text.Json;
using IAConector.Application.Services.Hosting;

namespace IAConector.Desktop.Services.Updates;

public interface IUpdateResumeStore {
    void Save(BotRunMode mode);

    BotRunMode? Take();
}

internal sealed class UpdateResumeStore : IUpdateResumeStore {

    public const string FileName = "iaconector-desktop.update.json";

    private readonly string _path;

    public UpdateResumeStore(string folder) {
        _path = Path.Combine(folder, FileName);
    }

    public void Save(BotRunMode mode) {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, JsonSerializer.Serialize(new ResumeFile(mode.ToString(), DateTimeOffset.UtcNow)));
    }

    public BotRunMode? Take() {
        if(!File.Exists(_path)) {
            return null;
        }

        try {
            var saved = JsonSerializer.Deserialize<ResumeFile>(File.ReadAllText(_path));
            return saved != null && Enum.TryParse<BotRunMode>(saved.Mode, out var mode) ? mode : null;
        } catch(Exception ex) when(ex is JsonException or IOException or UnauthorizedAccessException) {
            return null;
        } finally {
            TryDelete();
        }
    }

    private void TryDelete() {
        try {
            File.Delete(_path);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return;
        }
    }

    private sealed record ResumeFile(string Mode, DateTimeOffset SavedAt);
}