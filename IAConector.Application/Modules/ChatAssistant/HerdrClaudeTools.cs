using System.Text.Json;
using IAConector.Application.Modules.HerdrSessions;
using Maxxa.Shared.Abstractions.Ai;

namespace IAConector.Application.Modules.ChatAssistant;

internal static class HerdrClaudeTools {

    public const string ListSessions = "herdr_list_sessions";
    public const string ReadSession = "herdr_read_session";

    private static readonly JsonSerializerOptions JsonOptions = new() {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static IReadOnlyList<ClaudeToolDefinition> All { get; } = [
        new ClaudeToolDefinition {
            Name = ListSessions,
            Description =
                "Radar de las sesiones de agentes que el usuario tiene abiertas en herdr (pestañas de su terminal). " +
                "Devuelve por sesión: número, título, estado (working = trabajando, idle = esperando), carpeta, " +
                "resumen (recap) si el agente dejó uno, y sus últimas líneas. Solo lectura: no escribe en ninguna sesión.",
            InputSchema = new Dictionary<string, object> {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object>()
            }
        },
        new ClaudeToolDefinition {
            Name = ReadSession,
            Description =
                "Lee lo último que muestra la pantalla de una sesión de herdr, sin escribirle nada. " +
                "Úsala cuando el radar no alcance para entender en qué va una sesión.",
            InputSchema = new Dictionary<string, object> {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object> {
                    ["session"] = new Dictionary<string, object> {
                        ["type"] = "string",
                        ["description"] = "Número de la sesión según el radar, o su pane_id (ej. 'w3:p2')."
                    },
                    ["lines"] = new Dictionary<string, object> {
                        ["type"] = "integer",
                        ["description"] = "Cuántas líneas leer. Opcional; por defecto 40."
                    }
                },
                ["required"] = new[] { "session" }
            }
        }
    ];

    public static bool Handles(string toolName) {
        return toolName is ListSessions or ReadSession;
    }

    public static async Task<string> ExecuteAsync(IHerdrSessionManager manager, ClaudeToolCall call, CancellationToken cancellationToken) {
        return call.Name switch {
            ListSessions => await ListAsync(manager, cancellationToken),
            ReadSession => await ReadAsync(manager, call.InputJson, cancellationToken),
            _ => throw new InvalidOperationException($"Herramienta de herdr desconocida: '{call.Name}'.")
        };
    }

    private static async Task<string> ListAsync(IHerdrSessionManager manager, CancellationToken cancellationToken) {
        var radar = await manager.BuildRadarAsync(cancellationToken);
        var sessions = radar.Select(entry => new {
            number = entry.Session.Number,
            pane_id = entry.Session.Agent.PaneId,
            title = entry.Session.Agent.Title,
            status = entry.Session.Agent.Status,
            workspace_id = entry.Session.Agent.WorkspaceId,
            cwd = entry.Session.Agent.Cwd,
            recap = entry.Recap,
            tail = entry.Tail
        });

        return JsonSerializer.Serialize(new { count = radar.Count, sessions }, JsonOptions);
    }

    private static async Task<string> ReadAsync(IHerdrSessionManager manager, string? inputJson, CancellationToken cancellationToken) {
        using var input = JsonDocument.Parse(string.IsNullOrWhiteSpace(inputJson) ? "{}" : inputJson);
        var root = input.RootElement;

        var selector = root.TryGetProperty("session", out var sessionProp)
            ? sessionProp.ValueKind == JsonValueKind.Number ? sessionProp.GetRawText() : sessionProp.GetString()
            : null;
        if(string.IsNullOrWhiteSpace(selector)) {
            throw new InvalidOperationException("herdr_read_session requiere 'session'.");
        }

        int? lines = root.TryGetProperty("lines", out var linesProp) && linesProp.ValueKind == JsonValueKind.Number && linesProp.TryGetInt32(out var parsedLines) ? parsedLines : null;

        var reading = await manager.ReadAsync(selector, lines, cancellationToken)
            ?? throw new InvalidOperationException($"No existe la sesión '{selector}' (o está fuera de la carpeta permitida). Revisa el radar con {ListSessions}.");

        return JsonSerializer.Serialize(new {
            number = reading.Session.Number,
            title = reading.Session.Agent.Title,
            status = reading.Session.Agent.Status,
            lines = reading.Lines,
            truncated = reading.Truncated,
            text = reading.Text
        }, JsonOptions);
    }
}
