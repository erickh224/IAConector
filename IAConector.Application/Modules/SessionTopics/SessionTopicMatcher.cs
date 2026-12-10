using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Persistence;

namespace IAConector.Application.Modules.SessionTopics;

/// <summary>
/// Decide qué tema guardado es de cada sesión viva, en tres pasadas y sin repetir temas:
/// <list type="number">
/// <item>Misma terminal.</item>
/// <item>Tema sin terminal (guardado antes de conocerla) en el mismo pane.</item>
/// <item>Tras reiniciar herdr todas las terminales son nuevas: tema cuya terminal ya no existe, en el mismo pane y con el mismo nombre.</item>
/// </list>
/// Un pane reciclado por otra pestaña no hereda el tema: su terminal es otra y su nombre también.
/// </summary>
internal static class SessionTopicMatcher {

    public static IReadOnlyDictionary<HerdrSession, SessionTopicLink> Match(
        IReadOnlyList<HerdrSession> sessions,
        IReadOnlyList<SessionTopicLink> links,
        Func<HerdrSession, string> topicName) {
        var matches = new Dictionary<HerdrSession, SessionTopicLink>(ReferenceEqualityComparer.Instance);
        var free = links.ToList();
        var liveTerminals = sessions.Select(s => s.Agent.TerminalId).Where(t => t.Length > 0).ToHashSet(StringComparer.Ordinal);

        Claim(sessions, free, matches, (session, link) =>
            session.Agent.TerminalId.Length > 0 && string.Equals(link.TerminalId, session.Agent.TerminalId, StringComparison.Ordinal));
        Claim(sessions, free, matches, (session, link) =>
            link.TerminalId.Length == 0 && string.Equals(link.PaneId, session.Agent.PaneId, StringComparison.Ordinal));
        Claim(sessions, free, matches, (session, link) =>
            !liveTerminals.Contains(link.TerminalId)
            && string.Equals(link.PaneId, session.Agent.PaneId, StringComparison.Ordinal)
            && string.Equals(link.Name, topicName(session), StringComparison.Ordinal));
        return matches;
    }

    private static void Claim(
        IReadOnlyList<HerdrSession> sessions,
        List<SessionTopicLink> free,
        Dictionary<HerdrSession, SessionTopicLink> matches,
        Func<HerdrSession, SessionTopicLink, bool> belongs) {
        foreach(var session in sessions.Where(s => !matches.ContainsKey(s))) {
            var link = free.FirstOrDefault(l => belongs(session, l));
            if(link != null) {
                matches[session] = link;
                free.Remove(link);
            }
        }
    }
}
