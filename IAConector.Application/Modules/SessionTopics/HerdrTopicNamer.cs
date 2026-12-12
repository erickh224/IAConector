using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Application.Modules.SessionTopics;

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

    public static bool WorkspaceNameUnknown(HerdrSession session, IReadOnlyDictionary<string, string> workspaceNames) {
        return session.WorkspaceLabel == null && string.IsNullOrWhiteSpace(workspaceNames.GetValueOrDefault(session.Agent.WorkspaceId));
    }

    private static string? FirstNonEmpty(params string?[] values) {
        return values.Select(v => v?.Trim()).FirstOrDefault(v => !string.IsNullOrEmpty(v));
    }
}
