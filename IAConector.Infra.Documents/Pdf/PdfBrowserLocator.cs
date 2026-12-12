namespace IAConector.Infra.Documents.Pdf;

public enum PdfPlatform {
    Windows,
    MacOs,
    Linux
}

public static class PdfBrowserLocator {

    private static readonly string[] _windowsInstalls = [
        Path.Combine("Microsoft", "Edge", "Application", "msedge.exe"),
        Path.Combine("Google", "Chrome", "Application", "chrome.exe")
    ];

    private static readonly string[] _macApplications = [
        "Microsoft Edge.app/Contents/MacOS/Microsoft Edge",
        "Google Chrome.app/Contents/MacOS/Google Chrome",
        "Chromium.app/Contents/MacOS/Chromium"
    ];

    private static readonly string[] _linuxCommands = ["microsoft-edge", "microsoft-edge-stable", "google-chrome", "google-chrome-stable", "chromium", "chromium-browser"];

    public static string? Find(string? configured) {
        return Find(configured, CurrentPlatform(), File.Exists, Environment.GetEnvironmentVariable);
    }

    public static string? Find(string? configured, PdfPlatform platform, Func<string, bool> exists, Func<string, string?> environment) {
        if(!string.IsNullOrWhiteSpace(configured)) {
            var path = configured.Trim().Trim('"');
            return IsAbsolute(path, platform) && exists(path) ? path : null;
        }

        return Candidates(platform, environment).FirstOrDefault(exists);
    }

    private static IEnumerable<string> Candidates(PdfPlatform platform, Func<string, string?> environment) {
        switch(platform) {
            case PdfPlatform.Windows:
                foreach(var install in _windowsInstalls) {
                    foreach(var root in new[] { "ProgramFiles(x86)", "ProgramFiles", "LOCALAPPDATA" }.Select(environment).OfType<string>().Where(r => r.Length > 0)) {
                        yield return Path.Combine(root, install);
                    }
                }

                foreach(var found in OnPath(["msedge.exe", "chrome.exe"], platform, environment)) {
                    yield return found;
                }

                break;
            case PdfPlatform.MacOs:
                var home = environment("HOME");
                foreach(var app in _macApplications) {
                    yield return "/Applications/" + app;
                    if(!string.IsNullOrEmpty(home)) {
                        yield return $"{home.TrimEnd('/')}/Applications/{app}";
                    }
                }

                break;
            default:
                foreach(var found in OnPath(_linuxCommands, platform, environment)) {
                    yield return found;
                }

                break;
        }
    }

    private static IEnumerable<string> OnPath(IEnumerable<string> names, PdfPlatform platform, Func<string, string?> environment) {
        var windows = platform == PdfPlatform.Windows;
        var directories = (environment("PATH") ?? string.Empty).Split(windows ? ';' : ':', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => d.Trim('"'))
            .Where(d => IsAbsolute(d, platform))
            .ToList();
        foreach(var name in names) {
            foreach(var directory in directories) {
                yield return windows ? Path.Combine(directory, name) : $"{directory.TrimEnd('/')}/{name}";
            }
        }
    }

    private static bool IsAbsolute(string path, PdfPlatform platform) {
        return platform == PdfPlatform.Windows ? Path.IsPathFullyQualified(path) : path.StartsWith('/');
    }

    private static PdfPlatform CurrentPlatform() {
        return OperatingSystem.IsWindows() ? PdfPlatform.Windows : OperatingSystem.IsMacOS() ? PdfPlatform.MacOs : PdfPlatform.Linux;
    }
}
