using System.Globalization;
using IAConector.Application.Options;
using Maxxa.Shared.Abstractions.Herdr;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrSessionManager : IHerdrSessionManager {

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

    public async Task<HerdrSessionReading?> ReadAsync(string selector, int? lines, CancellationToken cancellationToken = default) {
        var sessions = await ListAsync(cancellationToken);
        var session = FindSession(sessions, selector.Trim());
        if(session == null) {
            return null;
        }

        var maxLines = Math.Max(1, _options.MaxReadLines);
        var requestedLines = Math.Clamp(lines ?? _options.DefaultReadLines, 1, maxLines);
        var raw = await _herdrClient.ReadAsync(session.Agent.PaneId, requestedLines, cancellationToken);
        var text = raw.TrimEnd();

        var maxChars = Math.Max(1, _options.MaxReadChars);
        var truncated = text.Length > maxChars;
        if(truncated) {
            text = text[^maxChars..];
        }

        return new HerdrSessionReading(session, requestedLines, text, truncated);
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
