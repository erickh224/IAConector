using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Application.Modules.SessionTopics;

/// <summary>
/// Nombre del tema de una sesión: "&lt;workspace&gt; · &lt;pestaña&gt;", por ejemplo "Generic · Soportes". El workspace es
/// el nombre que tiene en herdr (consultado en cada ciclo); Telegram:WorkspaceNames lo puede reemplazar y, si no hay
/// ninguno, queda el workspace_id. Sin el número del radar (cambia al abrir o cerrar otras) ni el título del agente
/// (cambia con cada tarea y haría renombrar el tema a cada rato).
/// </summary>
internal static class HerdrTopicNamer {

    public const int MaxLength = 128;
    private const string _separator = " · ";

    public static string Name(HerdrSession session, IReadOnlyDictionary<string, string> workspaceNames) {
        var workspaceId = session.Agent.WorkspaceId;
        var workspace = FirstNonEmpty(workspaceNames.GetValueOrDefault(workspaceId), session.WorkspaceLabel, workspaceId);
        var label = FirstNonEmpty(session.TabLabel, session.Agent.Name, session.Agent.PaneId) ?? "sesión";
        var name = workspace == null ? label : workspace + _separator + label;
        return name.Length <= MaxLength ? name : name[..(MaxLength - 1)].TrimEnd() + "…";
    }

    /// <summary>
    /// herdr no informó el nombre del workspace (falló la consulta) y no hay alias: el nombre calculado caería al
    /// workspace_id, así que no conviene renombrar un tema que ya existe.
    /// </summary>
    public static bool WorkspaceNameUnknown(HerdrSession session, IReadOnlyDictionary<string, string> workspaceNames) {
        return session.WorkspaceLabel == null && string.IsNullOrWhiteSpace(workspaceNames.GetValueOrDefault(session.Agent.WorkspaceId));
    }

    private static string? FirstNonEmpty(params string?[] values) {
        return values.Select(v => v?.Trim()).FirstOrDefault(v => !string.IsNullOrEmpty(v));
    }
}
