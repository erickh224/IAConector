using System.Text.Json;
using IAConector.Abstractions.Herdr;

namespace IAConector.Infra.Herdr;

public static class HerdrAgentListParser {

    public static IReadOnlyList<HerdrAgent> Parse(string json) {
        using var document = ParseDocument(json);
        if(!TryGetResultArray(document.RootElement, "agents", out var agents)) {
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
                agent.TryGetProperty("state_change_seq", out var seq) && seq.ValueKind == JsonValueKind.Number && seq.TryGetInt64(out var seqValue) ? seqValue : 0,
                GetString(agent, "terminal_id"),
                agent.TryGetProperty("agent_session", out var agentSession) ? GetString(agentSession, "value") : string.Empty));
        }

        return parsed;
    }

    public static IReadOnlyList<HerdrTab> ParseTabs(string json) {
        using var document = ParseDocument(json);
        if(!TryGetResultArray(document.RootElement, "tabs", out var tabs)) {
            return [];
        }

        return tabs.EnumerateArray()
            .Select(tab => new HerdrTab(GetString(tab, "tab_id"), GetString(tab, "workspace_id"), GetString(tab, "label")))
            .Where(tab => tab.TabId.Length > 0)
            .ToList();
    }

    public static IReadOnlyList<HerdrPane> ParsePanes(string json) {
        using var document = ParseDocument(json);
        if(!TryGetResultArray(document.RootElement, "panes", out var panes)) {
            return [];
        }

        return panes.EnumerateArray()
            .Select(pane => new HerdrPane(GetString(pane, "pane_id"), GetString(pane, "tab_id"), GetString(pane, "workspace_id"), GetString(pane, "agent"), GetString(pane, "cwd")))
            .Where(pane => pane.PaneId.Length > 0)
            .ToList();
    }

    public static IReadOnlyList<HerdrWorkspace> ParseWorkspaces(string json) {
        using var document = ParseDocument(json);
        if(!TryGetResultArray(document.RootElement, "workspaces", out var workspaces)) {
            return [];
        }

        return workspaces.EnumerateArray()
            .Select(workspace => new HerdrWorkspace(GetString(workspace, "workspace_id"), GetString(workspace, "label").Trim()))
            .Where(workspace => workspace.WorkspaceId.Length > 0)
            .ToList();
    }

    public static string ParseCreatedRootPaneId(string json) {
        using var document = ParseDocument(json);
        if(document.RootElement.TryGetProperty("result", out var result)
            && result.ValueKind == JsonValueKind.Object
            && result.TryGetProperty("root_pane", out var rootPane)) {
            var paneId = GetString(rootPane, "pane_id");
            if(paneId.Length > 0) {
                return paneId;
            }
        }

        throw new HerdrException(HerdrErrorKind.InvalidResponse, "herdr no devolvió el panel de la pestaña creada");
    }

    private static JsonDocument ParseDocument(string json) {
        JsonDocument document;
        try {
            document = JsonDocument.Parse(json);
        } catch(JsonException ex) {
            throw HerdrErrors.InvalidResponse(ex);
        }

        if(document.RootElement.ValueKind != JsonValueKind.Object) {
            document.Dispose();
            throw HerdrErrors.InvalidResponse();
        }

        var error = HerdrErrors.FromErrorElement(document.RootElement);
        if(error != null) {
            document.Dispose();
            throw error;
        }

        return document;
    }

    private static bool TryGetResultArray(JsonElement root, string name, out JsonElement array) {
        if(root.TryGetProperty("result", out var result)
            && result.ValueKind == JsonValueKind.Object
            && result.TryGetProperty(name, out array)
            && array.ValueKind == JsonValueKind.Array) {
            return true;
        }

        array = default;
        return false;
    }

    private static string GetString(JsonElement element, string name) {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }
}
