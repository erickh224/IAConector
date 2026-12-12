using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace IAConector.Infra.LocalControl;

public sealed partial record LocalControlEndpoint(string Name, string? SocketPath) {

    public const string PipePrefix = "iaconector-admin-";

    public const string SocketDirectoryName = "control";

    public const string DefaultSocketName = "admin";

    public const int MaxSocketPathBytes = 103;

    private const int _fingerprintChars = 16;

    public bool UsesNamedPipe => SocketPath == null;

    public string Address => UsesNamedPipe ? $@"\\.\pipe\{Name}" : SocketPath!;

    public static LocalControlEndpoint Resolve(string dataDirectory, string? configuredName) {
        return Resolve(dataDirectory, configuredName, OperatingSystem.IsWindows());
    }

    internal static LocalControlEndpoint Resolve(string dataDirectory, string? configuredName, bool namedPipe) {
        var name = string.IsNullOrWhiteSpace(configuredName) ? null : configuredName.Trim();
        if(name != null && !NamePattern().IsMatch(name)) {
            throw new ArgumentException($"LocalControl:Endpoint «{name}» no es un nombre válido: usa solo letras, números, punto, guion y guion bajo (hasta 64).", nameof(configuredName));
        }

        var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        if(namedPipe) {
            return new LocalControlEndpoint(name ?? PipePrefix + Fingerprint(directory), null);
        }

        var socketName = name ?? DefaultSocketName;
        return new LocalControlEndpoint(socketName, Path.Combine(directory, SocketDirectoryName, socketName + ".sock"));
    }

    private static string Fingerprint(string directory) {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(directory.ToUpperInvariant()));
        return Convert.ToHexString(hash)[.._fingerprintChars].ToLowerInvariant();
    }

    [GeneratedRegex("^[A-Za-z0-9._-]{1,64}$")]
    private static partial Regex NamePattern();
}
