using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Styling;

namespace IAConector.Desktop.Services;

public enum ThemePreference {
    System,
    Light,
    Dark
}

public interface IThemePreferenceStore {
    ThemePreference Load();

    void Save(ThemePreference preference);
}

public sealed class ThemePreferenceStore : IThemePreferenceStore {

    public const string FileName = "iaconector-desktop.preferences.json";

    private static readonly JsonSerializerOptions _json = new() {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) }
    };

    private readonly string _path;

    public ThemePreferenceStore(string folder) {
        _path = Path.Combine(folder, FileName);
    }

    public string FilePath => _path;

    public ThemePreference Load() {
        try {
            if(!File.Exists(_path)) {
                return ThemePreference.System;
            }

            var stored = JsonSerializer.Deserialize<DesktopPreferences>(File.ReadAllText(_path), _json);
            return stored?.Theme is { } theme && Enum.IsDefined(theme) ? theme : ThemePreference.System;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) {
            return ThemePreference.System;
        }
    }

    public void Save(ThemePreference preference) {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new DesktopPreferences(preference), _json));
        File.Move(temporary, _path, overwrite: true);
    }

    private sealed record DesktopPreferences(ThemePreference Theme);
}

public interface IThemeService {
    ThemePreference Current { get; }

    void Apply(ThemePreference preference);
}

public sealed class ThemeService : IThemeService {

    private readonly IThemePreferenceStore _store;

    public ThemeService(IThemePreferenceStore store) {
        _store = store;
        Current = store.Load();
    }

    public ThemePreference Current { get; private set; }

    public static ThemeVariant ToVariant(ThemePreference preference) {
        return preference switch {
            ThemePreference.Light => ThemeVariant.Light,
            ThemePreference.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    public void ApplyStored() {
        SetVariant(Current);
    }

    public void Apply(ThemePreference preference) {
        Current = preference;
        SetVariant(preference);
        _store.Save(preference);
    }

    private static void SetVariant(ThemePreference preference) {
        if(Avalonia.Application.Current is { } app) {
            app.RequestedThemeVariant = ToVariant(preference);
        }
    }
}
