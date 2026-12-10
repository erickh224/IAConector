using System.Text.Json;
using IAConector.Abstractions.Herdr;

namespace IAConector.Infra.Herdr;

public static class HerdrAgentListParser {

    public static IReadOnlyList<HerdrAgent> Parse(string json) {
        using var document = JsonDocument.Parse(json);
        if(!document.RootElement.TryGetProperty("result", out var result)
            || !result.TryGetProperty("agents", out var agents)
            || agents.ValueKind != JsonValueKind.Array) {
            return [];
        }

        var parsed = new List<HerdrAgent>();
        foreach(var agent in agents.EnumerateArray()) {
            var paneId = GetString(agent, "pane_id");
            if(paneId.Length == 0) {
                continue;
            }

            var title = GetString(agent, "terminal_title_stripped");
            parsed.Add(new HerdrAgent(
                paneId,
                GetString(agent, "workspace_id"),
                GetString(agent, "tab_id"),
                GetString(agent, "agent"),
                GetString(agent, "agent_status"),
                title.Length > 0 ? title : GetString(agent, "terminal_title"),
                GetString(agent, "cwd"),
                agent.TryGetProperty("focused", out var focused) && focused.ValueKind == JsonValueKind.True,
                GetString(agent, "name"),
                agent.TryGetProperty("state_change_seq", out var seq) && seq.TryGetInt64(out var seqValue) ? seqValue : 0,
                GetString(agent, "terminal_id"),
                agent.TryGetProperty("agent_session", out var agentSession) && agentSession.ValueKind == JsonValueKind.Object ? GetString(agentSession, "value") : string.Empty));
        }

        return parsed;
    }

    public static IReadOnlyList<HerdrTab> ParseTabs(string json) {
        using var document = JsonDocument.Parse(json);
        if(!document.RootElement.TryGetProperty("result", out var result)
            || !result.TryGetProperty("tabs", out var tabs)
            || tabs.ValueKind != JsonValueKind.Array) {
            return [];
        }

        return tabs.EnumerateArray()
            .Select(tab => new HerdrTab(GetString(tab, "tab_id"), GetString(tab, "workspace_id"), GetString(tab, "label")))
            .Where(tab => tab.TabId.Length > 0)
            .ToList();
    }

    public static IReadOnlyList<HerdrWorkspace> ParseWorkspaces(string json) {
        using var document = JsonDocument.Parse(json);
        if(!document.RootElement.TryGetProperty("result", out var result)
            || !result.TryGetProperty("workspaces", out var workspaces)
            || workspaces.ValueKind != JsonValueKind.Array) {
            return [];
        }

        return workspaces.EnumerateArray()
            .Select(workspace => new HerdrWorkspace(GetString(workspace, "workspace_id"), GetString(workspace, "label").Trim()))
            .Where(workspace => workspace.WorkspaceId.Length > 0)
            .ToList();
    }

    public static string ParseCreatedRootPaneId(string json) {
        using var document = JsonDocument.Parse(json);
        if(document.RootElement.TryGetProperty("result", out var result)
            && result.TryGetProperty("root_pane", out var rootPane)) {
            var paneId = GetString(rootPane, "pane_id");
            if(paneId.Length > 0) {
                return paneId;
            }
        }

        throw new InvalidOperationException("herdr no devolvió el panel de la pestaña creada.");
    }

    private static string GetString(JsonElement element, string name) {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }
}
