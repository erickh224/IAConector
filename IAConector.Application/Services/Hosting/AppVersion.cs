using System.Reflection;
using System.Runtime.InteropServices;

namespace IAConector.Application.Services.Hosting;

/// <summary>
/// La versión del programa que corre: la del tag vX.Y.Z con que se publicó o, en un build local, 1.0.0-&lt;fecha&gt;. Si
/// el build anotó el commit (+&lt;sha&gt;), se acorta a 7 caracteres.
/// </summary>
public static class AppVersion {

    public const string Unknown = "desconocida";

    private const int CommitChars = 7;

    public static string Current { get; } = Describe(Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>«IAConector 1.2.3 (win-x64)»: lo que muestran /version, /ayuda, el log al arrancar y <c>iaconector --version</c>.</summary>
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
        return commit.Length == 0 ? version[..plus] : $"{version[..plus]}+{(commit.Length > CommitChars ? commit[..CommitChars] : commit)}";
    }
}
