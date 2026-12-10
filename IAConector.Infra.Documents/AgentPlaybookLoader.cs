using System.Security.Cryptography;
using System.Text;
using IAConector.Infra.Documents.Options;
using IAConector.Abstractions.Knowledge;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Documents;

public sealed class AgentPlaybookLoader : IAgentPlaybookLoader {

    private readonly IOptionsMonitor<LocalKnowledgeOptions> _options;
    private readonly ILogger<AgentPlaybookLoader> _logger;
    private readonly object _cacheLock = new();
    private string? _cachedFingerprint;
    private string _cachedInstructions = string.Empty;

    public AgentPlaybookLoader(IOptionsMonitor<LocalKnowledgeOptions> options, ILogger<AgentPlaybookLoader> logger) {
        _options = options;
        _logger = logger;
    }

    public Task<string> LoadSystemInstructionsAsync(CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        if(!options.Enabled || !options.PlaybookEnabled || string.IsNullOrWhiteSpace(options.RootPath)) {
            return Task.FromResult(string.Empty);
        }

        var root = Path.GetFullPath(options.RootPath.Trim());
        var playbookDir = Path.Combine(root, options.PlaybookFolderName);
        if(!Directory.Exists(playbookDir)) {
            Directory.CreateDirectory(playbookDir);
            return Task.FromResult(string.Empty);
        }

        var files = ResolvePlaybookFiles(playbookDir, options);
        var fingerprint = BuildFingerprint(files);
        lock(_cacheLock) {
            if(fingerprint == _cachedFingerprint) {
                return Task.FromResult(_cachedInstructions);
            }
        }

        var builder = new StringBuilder();
        foreach(var file in files) {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            string text;
            try {
                text = File.ReadAllText(file, Encoding.UTF8);
            } catch(Exception ex) {
                _logger.LogWarning(ex, "No se pudo leer el archivo de guion {File}", relative);
                continue;
            }

            if(string.IsNullOrWhiteSpace(text)) {
                continue;
            }

            if(builder.Length > 0) {
                builder.AppendLine().AppendLine("---").AppendLine();
            }

            builder.AppendLine($"## Fuente: {relative}");
            builder.AppendLine(text.Trim());
        }

        var instructions = builder.ToString().Trim();
        if(instructions.Length > options.MaxPlaybookChars) {
            instructions = instructions[..options.MaxPlaybookChars] + "\n\n[... guion truncado por MaxPlaybookChars ...]";
        }

        lock(_cacheLock) {
            _cachedFingerprint = fingerprint;
            _cachedInstructions = instructions;
        }

        _logger.LogInformation("Guion del agente recargado ({FileCount} archivos, {CharCount} chars)", files.Count, instructions.Length);
        return Task.FromResult(instructions);
    }

    private static IReadOnlyList<string> ResolvePlaybookFiles(string playbookDir, LocalKnowledgeOptions options) {
        var manifestPath = Path.Combine(playbookDir, options.ManifestFileName);
        if(File.Exists(manifestPath)) {
            var fromManifest = new List<string>();
            foreach(var rawLine in File.ReadAllLines(manifestPath, Encoding.UTF8)) {
                var line = rawLine.Trim();
                if(string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) {
                    continue;
                }

                var candidate = Path.GetFullPath(Path.Combine(playbookDir, line.Replace('/', Path.DirectorySeparatorChar)));
                var playbookPrefix = playbookDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if(!candidate.StartsWith(playbookPrefix, StringComparison.OrdinalIgnoreCase)
                    && !candidate.Equals(playbookDir, StringComparison.OrdinalIgnoreCase)) {
                    continue;
                }

                if(File.Exists(candidate)
                    && !Path.GetFileName(candidate).Equals(options.ManifestFileName, StringComparison.OrdinalIgnoreCase)) {
                    fromManifest.Add(candidate);
                }
            }

            if(fromManifest.Count > 0) {
                return fromManifest;
            }
        }

        return Directory.EnumerateFiles(playbookDir, "*.md", SearchOption.TopDirectoryOnly)
            .Where(f => !Path.GetFileName(f).Equals(options.ManifestFileName, StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string BuildFingerprint(IReadOnlyList<string> files) {
        using var sha = SHA256.Create();
        var buffer = new StringBuilder();
        foreach(var file in files) {
            var info = new FileInfo(file);
            buffer.Append(info.FullName)
                .Append('|')
                .Append(info.Exists ? info.Length : 0)
                .Append('|')
                .Append(info.Exists ? info.LastWriteTimeUtc.Ticks : 0)
                .Append(';');
        }

        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(buffer.ToString()));
        return Convert.ToHexString(hash);
    }
}
