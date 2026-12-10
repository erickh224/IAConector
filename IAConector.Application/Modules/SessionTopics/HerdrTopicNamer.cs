using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Application.Modules.SessionTopics;

/// <summary>
/// Nombre del tema de una sesión: "w3 · Soportes". Sin el número del radar (cambia al abrir o cerrar otras)
/// ni el título del agente (cambia con cada tarea y haría renombrar el tema a cada rato).
/// </summary>
internal static class HerdrTopicNamer {

    public const int MaxLength = 128;
    private const string Separator = " · ";

    public static string Name(HerdrSession session, IReadOnlyDictionary<string, string> workspaceNames) {
        var workspaceId = session.Agent.WorkspaceId;
        var workspace = workspaceNames.TryGetValue(workspaceId, out var alias) && !string.IsNullOrWhiteSpace(alias) ? alias.Trim() : workspaceId;
        var label = FirstNonEmpty(session.TabLabel, session.Agent.Name, session.Agent.PaneId);
        var name = string.IsNullOrWhiteSpace(workspace) ? label : workspace + Separator + label;
        return name.Length <= MaxLength ? name : name[..(MaxLength - 1)].TrimEnd() + "…";
    }

    private static string FirstNonEmpty(params string[] values) {
        return values.Select(v => v.Trim()).FirstOrDefault(v => v.Length > 0) ?? "sesión";
    }
}
