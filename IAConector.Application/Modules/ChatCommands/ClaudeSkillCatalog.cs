using System.Text.Json;
using System.Text.RegularExpressions;
using IAConector.Application.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatCommands;

/// <param name="Source">De dónde viene: «tuya», «proyecto» o el nombre del plugin.</param>
public sealed record ClaudeSkill(string Name, string Description, string Source);

/// <summary>
/// Las skills y comandos que Claude Code ofrece con «/», leídos del disco: los del usuario (~/.claude), los del
/// proyecto (&lt;carpeta&gt;/.claude) y los de los plugins instalados que no están apagados. Las que trae Claude Code
/// (/compact, /review…) no están en disco: igual se pueden escribir en el tema. Solo se lee el encabezado de cada
/// archivo; un nombre que no sea un comando simple se descarta, porque se manda tal cual al agente.
/// </summary>
internal sealed partial class ClaudeSkillCatalog {

    private const string UserSource = "tuya";
    private const string ProjectSource = "proyecto";

    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;

    public ClaudeSkillCatalog(IOptionsMonitor<HerdrSessionsOptions> options) {
        _options = options;
    }

    /// <summary>La carpeta .claude del usuario: la que contiene Herdr:ClaudeProjectsPath, o ~/.claude.</summary>
    public string ClaudeDirectory {
        get {
            var projects = _options.CurrentValue.ClaudeProjectsPath;
            return string.IsNullOrWhiteSpace(projects)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude")
                : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(projects.Trim())) ?? projects.Trim();
        }
    }

    /// <summary>Sin repetidos: primero las del usuario, después las del proyecto y al final las de cada plugin.</summary>
    public IReadOnlyList<ClaudeSkill> List(string? projectDirectory) {
        var claudeDir = ClaudeDirectory;
        var all = new List<ClaudeSkill>();
        all.AddRange(SkillsIn(Path.Combine(claudeDir, "skills"), string.Empty, UserSource));
        all.AddRange(CommandsIn(Path.Combine(claudeDir, "commands"), string.Empty, UserSource));
        if(!string.IsNullOrWhiteSpace(projectDirectory)) {
            var projectClaude = Path.Combine(projectDirectory, ".claude");
            if(!SamePath(projectClaude, claudeDir)) {
                all.AddRange(SkillsIn(Path.Combine(projectClaude, "skills"), string.Empty, ProjectSource));
                all.AddRange(CommandsIn(Path.Combine(projectClaude, "commands"), string.Empty, ProjectSource));
            }
        }

        foreach(var (name, dir) in EnabledPlugins(claudeDir)) {
            all.AddRange(SkillsIn(Path.Combine(dir, "skills"), name + ":", name));
            all.AddRange(CommandsIn(Path.Combine(dir, "commands"), name + ":", name));
        }

        return all.Where(s => CommandName().IsMatch(s.Name)).DistinctBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static IReadOnlyList<ClaudeSkill> Filter(IReadOnlyList<ClaudeSkill> skills, string? query) {
        var needle = query?.Trim();
        if(string.IsNullOrEmpty(needle)) {
            return skills;
        }

        return skills.Where(s => $"{s.Name} {s.Source} {s.Description}".Contains(needle, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    /// <summary>YAML simple: «clave: valor» en una línea, o «clave: &gt;» / «|» con las líneas indentadas que siguen.</summary>
    internal static IReadOnlyDictionary<string, string> ParseFrontmatter(string text) {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var match = Frontmatter().Match(text.TrimStart('﻿'));
        if(!match.Success) {
            return result;
        }

        var lines = match.Groups["body"].Value.ReplaceLineEndings("\n").Split('\n');
        for(var i = 0; i < lines.Length; i++) {
            var pair = KeyValue().Match(lines[i]);
            if(!pair.Success) {
                continue;
            }

            var value = pair.Groups["value"].Value.Trim();
            if(BlockMarker().IsMatch(value)) {
                var block = new List<string>();
                while(i + 1 < lines.Length && (lines[i + 1].Length == 0 || char.IsWhiteSpace(lines[i + 1][0]))) {
                    block.Add(lines[++i].Trim());
                }

                value = string.Join(" ", block.Where(l => l.Length > 0)).Trim();
            }

            if(value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0]) {
                value = value[1..^1];
            }

            result[pair.Groups["key"].Value] = value;
        }

        return result;
    }

    private static IEnumerable<ClaudeSkill> SkillsIn(string dir, string prefix, string source) {
        foreach(var folder in Subdirectories(dir)) {
            var text = ReadText(Path.Combine(folder, "SKILL.md"));
            if(text == null) {
                continue;
            }

            var frontmatter = ParseFrontmatter(text);
            if(frontmatter.TryGetValue("user-invocable", out var invocable) && invocable.Equals("false", StringComparison.OrdinalIgnoreCase)) {
                continue;
            }

            var name = frontmatter.TryGetValue("name", out var declared) && declared.Length > 0 ? declared : Path.GetFileName(folder);
            yield return new ClaudeSkill(prefix + name, Describe(text, frontmatter), source);
        }
    }

    private static IEnumerable<ClaudeSkill> CommandsIn(string dir, string prefix, string source) {
        foreach(var file in Files(dir, "*.md")) {
            var text = ReadText(file) ?? string.Empty;
            yield return new ClaudeSkill(prefix + Path.GetFileNameWithoutExtension(file), Describe(text, ParseFrontmatter(text)), source);
        }

        foreach(var folder in Subdirectories(dir)) {
            foreach(var file in Files(folder, "*.md")) {
                var text = ReadText(file) ?? string.Empty;
                yield return new ClaudeSkill($"{prefix}{Path.GetFileName(folder)}:{Path.GetFileNameWithoutExtension(file)}", Describe(text, ParseFrontmatter(text)), source);
            }
        }
    }

    private static IEnumerable<(string Name, string Directory)> EnabledPlugins(string claudeDir) {
        using var installed = ReadJson(Path.Combine(claudeDir, "plugins", "installed_plugins.json"));
        using var settings = ReadJson(Path.Combine(claudeDir, "settings.json"));
        if(installed == null || !installed.RootElement.TryGetProperty("plugins", out var plugins) || plugins.ValueKind != JsonValueKind.Object) {
            return [];
        }

        var enabled = settings != null && settings.RootElement.ValueKind == JsonValueKind.Object && settings.RootElement.TryGetProperty("enabledPlugins", out var flags) && flags.ValueKind == JsonValueKind.Object
            ? flags.Clone()
            : (JsonElement?)null;
        var result = new List<(string, string)>();
        foreach(var plugin in plugins.EnumerateObject()) {
            if(enabled is { } map && map.TryGetProperty(plugin.Name, out var flag) && flag.ValueKind == JsonValueKind.False) {
                continue;
            }

            var entry = plugin.Value.ValueKind == JsonValueKind.Array ? plugin.Value.EnumerateArray().FirstOrDefault() : plugin.Value;
            if(entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("installPath", out var path) && path.ValueKind == JsonValueKind.String) {
                result.Add((plugin.Name.Split('@')[0], path.GetString()!));
            }
        }

        return result.OrderBy(p => p.Item1, StringComparer.OrdinalIgnoreCase);
    }

    private static string Describe(string text, IReadOnlyDictionary<string, string> frontmatter) {
        if(frontmatter.TryGetValue("description", out var description) && description.Length > 0) {
            return description;
        }

        var body = Frontmatter().Replace(text, string.Empty, 1);
        return body.ReplaceLineEndings("\n").Split('\n').Select(l => l.TrimStart('#').Trim()).FirstOrDefault(l => l.Length > 0) ?? string.Empty;
    }

    private static bool SamePath(string a, string b) {
        return string.Equals(Path.GetFullPath(a).TrimEnd(Path.DirectorySeparatorChar), Path.GetFullPath(b).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> Subdirectories(string dir) {
        try {
            return Directory.Exists(dir) ? Directory.GetDirectories(dir).Order(StringComparer.OrdinalIgnoreCase).ToList() : [];
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    private static IEnumerable<string> Files(string dir, string pattern) {
        try {
            return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern).Order(StringComparer.OrdinalIgnoreCase).ToList() : [];
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    private static string? ReadText(string file) {
        try {
            return File.Exists(file) ? File.ReadAllText(file) : null;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    private static JsonDocument? ReadJson(string file) {
        try {
            return File.Exists(file) ? JsonDocument.Parse(File.ReadAllText(file)) : null;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException) {
            return null;
        }
    }

    [GeneratedRegex(@"^---\r?\n(?<body>[\s\S]*?)\r?\n---")]
    private static partial Regex Frontmatter();

    [GeneratedRegex(@"^(?<key>[\w-]+):\s*(?<value>.*)$")]
    private static partial Regex KeyValue();

    [GeneratedRegex(@"^[>|][-+]?$")]
    private static partial Regex BlockMarker();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_.:-]{0,63}$")]
    private static partial Regex CommandName();
}
