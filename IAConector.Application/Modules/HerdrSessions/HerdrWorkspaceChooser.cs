using IAConector.Abstractions.Herdr;

namespace IAConector.Application.Modules.HerdrSessions;

internal static class HerdrWorkspaceChooser {

    public static async Task<string> ChooseAsync(IHerdrClient herdrClient, string? configured, CancellationToken cancellationToken) {
        if(!string.IsNullOrWhiteSpace(configured)) {
            return configured.Trim();
        }

        var agents = await herdrClient.ListAgentsAsync(cancellationToken);
        var recent = agents.FirstOrDefault(a => a.Focused) ?? agents.MaxBy(a => a.StateSeq);
        return recent?.WorkspaceId ?? string.Empty;
    }

    public static string Describe(string? configured) {
        return string.IsNullOrWhiteSpace(configured) ? "el workspace de la sesión enfocada (o el que elija herdr)" : $"el workspace {configured.Trim()}";
    }
}
