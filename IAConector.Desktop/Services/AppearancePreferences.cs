using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Styling;

namespace IAConector.Desktop.Services;

public enum ThemePreference {
    System,
    Light,
    Dark
}

public sealed record AppearancePreferences(ThemePreference Theme = ThemePreference.System, bool ReduceMotion = false) {

    public static readonly AppearancePreferences Default = new();
}

public interface IAppearancePreferenceStore {
    AppearancePreferences Load();

    void Save(AppearancePreferences preferences);
}

public sealed class AppearancePreferenceStore : IAppearancePreferenceStore {

    public const string FileName = "iaconector-desktop.preferences.json";

    private static readonly JsonSerializerOptions _json = new() {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) }
    };

    private readonly string _path;

    public AppearancePreferenceStore(string folder) {
        _path = Path.Combine(folder, FileName);
    }

    public string FilePath => _path;

    public AppearancePreferences Load() {
        try {
            if(!File.Exists(_path)) {
                return AppearancePreferences.Default;
            }

            var stored = JsonSerializer.Deserialize<AppearancePreferences>(File.ReadAllText(_path), _json) ?? AppearancePreferences.Default;
            return Enum.IsDefined(stored.Theme) ? stored : stored with { Theme = ThemePreference.System };
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) {
            return AppearancePreferences.Default;
        }
    }

    public void Save(AppearancePreferences preferences) {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(preferences, _json));
        File.Move(temporary, _path, overwrite: true);
    }
}

public interface IAppearanceService {
    ThemePreference Theme { get; }

    bool ReduceMotion { get; }

    void ApplyTheme(ThemePreference preference);

    void ApplyReduceMotion(bool reduce);
}

public sealed class AppearanceService : IAppearanceService {

    private readonly IAppearancePreferenceStore _store;
    private AppearancePreferences _current;

    public AppearanceService(IAppearancePreferenceStore store) {
        _store = store;
        _current = store.Load();
    }

    public ThemePreference Theme => _current.Theme;

    public bool ReduceMotion => _current.ReduceMotion;

    public static ThemeVariant ToVariant(ThemePreference preference) {
        return preference switch {
            ThemePreference.Light => ThemeVariant.Light,
            ThemePreference.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    public void ApplyStored() {
        SetVariant(_current.Theme);
    }

    public void ApplyTheme(ThemePreference preference) {
        SetVariant(preference);
        Save(_current with { Theme = preference });
    }

    public void ApplyReduceMotion(bool reduce) {
        Save(_current with { ReduceMotion = reduce });
    }

    private void Save(AppearancePreferences preferences) {
        _current = preferences;
        _store.Save(preferences);
    }

    private static void SetVariant(ThemePreference preference) {
        if(Avalonia.Application.Current is { } app) {
            app.RequestedThemeVariant = ToVariant(preference);
        }
    }
}
