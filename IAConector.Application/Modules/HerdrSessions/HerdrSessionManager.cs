using System.Globalization;
using IAConector.Application.Options;
using IAConector.Abstractions.Herdr;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrSessionManager : IHerdrSessionManager {

    private const int RadarParallelReads = 4;
    private const string WorkingStatus = "working";
    private const string ClaudeAgentKind = "claude";

    private readonly IHerdrClient _herdrClient;
    private readonly HerdrSessionsOptions _options;
    private readonly HerdrCreatedSessionRegistry _createdSessions;
    private readonly HerdrControllerIdentity _controller;

    public HerdrSessionManager(IHerdrClient herdrClient, IOptions<HerdrSessionsOptions> options, HerdrCreatedSessionRegistry createdSessions, HerdrControllerIdentity controller) {
        _herdrClient = herdrClient;
        _options = options.Value;
        _createdSessions = createdSessions;
        _controller = controller;
    }

    public async Task<IReadOnlyList<HerdrSession>> ListAsync(CancellationToken cancellationToken = default) {
        var root = NormalizeRoot(_options.AllowedRootPath);
        if(root == null) {
            return [];
        }

        var agents = await _herdrClient.ListAgentsAsync(cancellationToken);
        var tabLabelsTask = LoadTabLabelsAsync(cancellationToken);
        var workspaceLabelsTask = LoadWorkspaceLabelsAsync(cancellationToken);
        var tabLabels = await tabLabelsTask;
        var workspaceLabels = await workspaceLabelsTask;
        return agents
            .Where(agent => IsUnderRoot(agent.Cwd, root))
            .OrderBy(agent => agent.WorkspaceId, StringComparer.Ordinal)
            .ThenBy(agent => agent.TabId, StringComparer.Ordinal)
            .ThenBy(agent => agent.PaneId, StringComparer.Ordinal)
            .Select((agent, index) => {
                var label = tabLabels.GetValueOrDefault(agent.TabId, string.Empty);
                var workspaceLabel = workspaceLabels == null ? null : workspaceLabels.GetValueOrDefault(agent.WorkspaceId, string.Empty);
                return new HerdrSession(index + 1, agent, label, IsWritable(agent, label), workspaceLabel);
            })
            .ToList();
    }

    public async Task<HerdrSession?> FindAsync(string numberOrPaneId, CancellationToken cancellationToken = default) {
        var sessions = await ListAsync(cancellationToken);
        return FindSession(sessions, numberOrPaneId.Trim());
    }

    public bool IsAllowedDirectory(string path) {
        var root = NormalizeRoot(_options.AllowedRootPath);
        return root != null && IsUnderRoot(path, root);
    }

    private bool IsWritable(HerdrAgent agent, string tabLabel) {
        if(_createdSessions.Contains(agent.PaneId) || _controller.Matches(agent, tabLabel, _options.Controller)) {
            return true;
        }

        if(_options.WritableMode == HerdrWritableMode.All) {
            return string.Equals(agent.Agent, ClaudeAgentKind, StringComparison.OrdinalIgnoreCase);
        }

        return _options.WritableSessionNames.Any(name =>
                string.Equals(name, agent.Name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, tabLabel, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<Dictionary<string, string>> LoadTabLabelsAsync(CancellationToken cancellationToken) {
        try {
            var tabs = await _herdrClient.ListTabsAsync(cancellationToken) ?? [];
            return tabs
                .GroupBy(tab => tab.TabId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().Label, StringComparer.Ordinal);
        } catch(InvalidOperationException) {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }

    /// <summary>Nombre de cada workspace según herdr; null si herdr no respondió, para no confundirlo con "sin nombre".</summary>
    private async Task<Dictionary<string, string>?> LoadWorkspaceLabelsAsync(CancellationToken cancellationToken) {
        try {
            var workspaces = await _herdrClient.ListWorkspacesAsync(cancellationToken) ?? [];
            return workspaces
                .GroupBy(workspace => workspace.WorkspaceId, StringComparer.Ordinal)
                .ToDictionary(group => group.Key, group => group.First().Label, StringComparer.Ordinal);
        } catch(InvalidOperationException) {
            return null;
        }
    }

    public async Task<HerdrSessionReading?> ReadAsync(string numberOrPaneId, int? lines, CancellationToken cancellationToken = default) {
        var sessions = await ListAsync(cancellationToken);
        var session = FindSession(sessions, numberOrPaneId.Trim());
        if(session == null) {
            return null;
        }

        var maxLines = Math.Max(1, _options.MaxReadLines);
        var requestedLines = Math.Clamp(lines ?? _options.DefaultReadLines, 1, maxLines);
        var raw = await ReadScreenAsync(session, requestedLines, cancellationToken);
        var (text, truncated) = KeepEnd(AgentScreenTrimmer.StripChrome(raw), _options.MaxReadChars);

        return new HerdrSessionReading(session, requestedLines, text, truncated);
    }

    public async Task<IReadOnlyList<HerdrRadarEntry>> BuildRadarAsync(CancellationToken cancellationToken = default) {
        var sessions = await ListAsync(cancellationToken);
        using var throttle = new SemaphoreSlim(RadarParallelReads);
        var entries = await Task.WhenAll(sessions.Select(async session => {
            await throttle.WaitAsync(cancellationToken);
            try {
                return await BuildRadarEntryAsync(session, cancellationToken);
            } finally {
                throttle.Release();
            }
        }));

        return entries;
    }

    private async Task<HerdrRadarEntry> BuildRadarEntryAsync(HerdrSession session, CancellationToken cancellationToken) {
        try {
            var raw = await ReadScreenAsync(session, Math.Max(1, _options.RadarReadLines), cancellationToken);
            var content = AgentScreenTrimmer.StripChrome(raw);
            var (tail, _) = KeepEnd(AgentScreenTrimmer.Tail(content, Math.Max(1, _options.RadarTailLines)), _options.RadarTailChars);
            return new HerdrRadarEntry(session, AgentScreenTrimmer.ExtractRecap(content), tail);
        } catch(InvalidOperationException ex) {
            return new HerdrRadarEntry(session, null, $"(no se pudo leer: {ex.Message})");
        }
    }

    private Task<string> ReadScreenAsync(HerdrSession session, int lines, CancellationToken cancellationToken) {
        var source = string.Equals(session.Agent.Status, WorkingStatus, StringComparison.OrdinalIgnoreCase)
            ? HerdrReadSource.Visible
            : HerdrReadSource.History;
        return _herdrClient.ReadAsync(session.Agent.PaneId, lines, source, cancellationToken);
    }

    private static (string Text, bool Truncated) KeepEnd(string text, int maxChars) {
        var limit = Math.Max(1, maxChars);
        return text.Length > limit ? (text[^limit..], true) : (text, false);
    }

    private static HerdrSession? FindSession(IReadOnlyList<HerdrSession> sessions, string selector) {
        if(int.TryParse(selector, NumberStyles.None, CultureInfo.InvariantCulture, out var number)) {
            return sessions.FirstOrDefault(session => session.Number == number);
        }

        return sessions.FirstOrDefault(session => session.Agent.TerminalId.Length > 0 && string.Equals(session.Agent.TerminalId, selector, StringComparison.Ordinal))
            ?? sessions.FirstOrDefault(session => string.Equals(session.Agent.PaneId, selector, StringComparison.OrdinalIgnoreCase));
    }

    private static string? NormalizeRoot(string root) {
        if(string.IsNullOrWhiteSpace(root)) {
            return null;
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    }

    private static bool IsUnderRoot(string cwd, string root) {
        if(string.IsNullOrWhiteSpace(cwd)) {
            return false;
        }

        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(cwd));
        return path.Equals(root, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
