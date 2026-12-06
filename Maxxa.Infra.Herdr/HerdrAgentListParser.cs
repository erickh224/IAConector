using System.Text.Json;
using Maxxa.Shared.Abstractions.Herdr;

namespace Maxxa.Infra.Herdr;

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
                agent.TryGetProperty("focused", out var focused) && focused.ValueKind == JsonValueKind.True));
        }

        return parsed;
    }

    private static string GetString(JsonElement element, string name) {
        return element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
    }
}
