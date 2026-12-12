using System.Reflection;
using System.Runtime.InteropServices;

namespace IAConector.Application.Services.Hosting;

public static class AppVersion {

    public const string Unknown = "desconocida";

    private const int _commitChars = 7;

    public static string Current { get; } = Describe(Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    public static string Banner => $"IAConector {Current} ({RuntimeInformation.RuntimeIdentifier})";

    public static string Describe(string? informationalVersion) {
        var version = informationalVersion?.Trim();
        if(string.IsNullOrEmpty(version)) {
            return Unknown;
        }

        var plus = version.IndexOf('+');
        if(plus < 0) {
            return version;
        }

        var commit = version[(plus + 1)..];
        return commit.Length == 0 ? version[..plus] : $"{version[..plus]}+{(commit.Length > _commitChars ? commit[.._commitChars] : commit)}";
    }
}
