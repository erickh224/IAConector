using System.Globalization;
using IAConector.Application.Options;
using Maxxa.Shared.Abstractions.Herdr;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrSessionManager : IHerdrSessionManager {

    private const int RadarParallelReads = 4;
    private const string WorkingStatus = "working";

    private readonly IHerdrClient _herdrClient;
    private readonly HerdrSessionsOptions _options;

    public HerdrSessionManager(IHerdrClient herdrClient, IOptions<HerdrSessionsOptions> options) {
        _herdrClient = herdrClient;
        _options = options.Value;
    }

    public async Task<IReadOnlyList<HerdrSession>> ListAsync(CancellationToken cancellationToken = default) {
        var root = NormalizeRoot(_options.AllowedRootPath);
        if(root == null) {
            return [];
        }

        var agents = await _herdrClient.ListAgentsAsync(cancellationToken);
        return agents
            .Where(agent => IsUnderRoot(agent.Cwd, root))
            .OrderBy(agent => agent.WorkspaceId, StringComparer.Ordinal)
            .ThenBy(agent => agent.TabId, StringComparer.Ordinal)
            .ThenBy(agent => agent.PaneId, StringComparer.Ordinal)
            .Select((agent, index) => new HerdrSession(index + 1, agent))
            .ToList();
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

        return sessions.FirstOrDefault(session => string.Equals(session.Agent.PaneId, selector, StringComparison.OrdinalIgnoreCase));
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
