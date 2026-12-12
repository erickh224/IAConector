using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace IAConector.Application.Services.Hosting;

public enum UserConfigPlatform {
    Windows,
    MacOS,
    Linux
}

public static class UserConfigFile {

    public const string FileName = "config.json";

    public const string PathVariable = "IACONECTOR_CONFIG";

    private const string _folderName = "IAConector";

    private const string _baseAppSettingsFile = "appsettings.json";

    private static readonly JsonSerializerOptions _writeOptions = new() {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static UserConfigPlatform CurrentPlatform =>
        OperatingSystem.IsWindows() ? UserConfigPlatform.Windows
        : OperatingSystem.IsMacOS() ? UserConfigPlatform.MacOS
        : UserConfigPlatform.Linux;

    public static string ResolvePath() {
        return ResolvePath(
            Environment.GetEnvironmentVariable,
            CurrentPlatform,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
    }

    internal static string ResolvePath(Func<string, string?> environment, UserConfigPlatform platform, string home, string appData) {
        var configured = environment(PathVariable);
        if(!string.IsNullOrWhiteSpace(configured)) {
            return Path.GetFullPath(Environment.ExpandEnvironmentVariables(configured));
        }

        return Path.Combine(ResolveDirectory(environment, platform, home, appData), FileName);
    }

    private static string ResolveDirectory(Func<string, string?> environment, UserConfigPlatform platform, string home, string appData) {
        switch(platform) {
            case UserConfigPlatform.Windows:
                return Path.Combine(string.IsNullOrEmpty(appData) ? Path.Combine(home, "AppData", "Roaming") : appData, _folderName);
            case UserConfigPlatform.MacOS:
                return Path.Combine(home, "Library", "Application Support", _folderName);
            default:
                var xdg = environment("XDG_CONFIG_HOME");
                var configHome = !string.IsNullOrWhiteSpace(xdg) && Path.IsPathRooted(xdg) ? xdg : Path.Combine(home, ".config");
                return Path.Combine(configHome, _folderName);
        }
    }

    public static JsonObject Load(string path) {
        if(!File.Exists(path)) {
            return new JsonObject();
        }

        try {
            var text = File.ReadAllText(path);
            if(string.IsNullOrWhiteSpace(text)) {
                return new JsonObject();
            }

            return JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) as JsonObject
                ?? throw new InvalidDataException($"{path} no tiene un objeto JSON.");
        } catch(JsonException ex) {
            throw new InvalidDataException($"{path} no es JSON válido: {ex.Message}", ex);
        }
    }

    public static void Save(string path, JsonObject content) {
        var fullPath = Path.GetFullPath(path);
        var directory = Path.GetDirectoryName(fullPath)!;
        var temp = fullPath + ".tmp";
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None };
        if(OperatingSystem.IsWindows()) {
            Directory.CreateDirectory(directory);
        } else {
            Directory.CreateDirectory(directory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        using(var stream = new FileStream(temp, options)) {
            JsonSerializer.Serialize(stream, content, _writeOptions);
        }

        if(!OperatingSystem.IsWindows()) {
            File.SetUnixFileMode(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        File.Move(temp, fullPath, overwrite: true);
    }

    public static void AddTo(IConfigurationBuilder configuration, string path) {
        var source = new JsonConfigurationSource { Path = Path.GetFullPath(path), Optional = true, ReloadOnChange = false };
        source.ResolveFileProvider();
        var sources = configuration.Sources;
        var baseIndex = -1;
        for(var i = 0; i < sources.Count; i++) {
            if(sources[i] is JsonConfigurationSource { Path: _baseAppSettingsFile }) {
                baseIndex = i;
            }
        }

        if(baseIndex < 0) {
            configuration.Add(source);
            return;
        }

        sources.Insert(baseIndex + 1, source);
    }
}
