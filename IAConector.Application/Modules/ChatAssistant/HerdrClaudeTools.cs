using System.Text.Json;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Ai;

namespace IAConector.Application.Modules.ChatAssistant;

internal sealed record HerdrToolContext(IHerdrSessionManager Manager, IHerdrDelegationCoordinator Coordinator, HerdrRequester Requester, IConversationScope Scope);

internal static class HerdrClaudeTools {

    public const string ListSessions = "herdr_list_sessions";
    public const string ReadSession = "herdr_read_session";
    public const string DelegateTask = "herdr_delegate_task";
    public const string ListDelegations = "herdr_list_delegations";
    public const string CloseSession = "herdr_close_session";
    public const string CreateSession = "herdr_create_session";
    public const string SetPermissionMode = "herdr_set_permission_mode";

    private static readonly JsonSerializerOptions _jsonOptions = new() {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly ClaudeToolDefinition _listSessionsTool = new() {
        Name = ListSessions,
        Description =
            "Radar de las sesiones de agentes que el usuario tiene abiertas en herdr (pestañas de su terminal). " +
            "Devuelve por sesión: número, nombre de la pestaña, título, estado (working = trabajando, idle/done = libre, blocked = esperando un permiso), " +
            "si se puede escribir en ella (writable), carpeta, resumen (recap) y sus últimas líneas. Solo lectura.",
        InputSchema = new Dictionary<string, object> {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object>()
        }
    };

    private static readonly ClaudeToolDefinition _readSessionTool = new() {
        Name = ReadSession,
        Description =
            "Lee lo último que muestra la pantalla de una sesión de herdr, sin escribirle nada. " +
            "Úsala cuando el radar no alcance para entender en qué va una sesión, o para sacar información de una sesión y pasársela a otra.",
        InputSchema = new Dictionary<string, object> {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object> {
                ["session"] = SessionProperty(),
                ["lines"] = new Dictionary<string, object> {
                    ["type"] = "integer",
                    ["description"] = "Cuántas líneas leer. Opcional; por defecto 40."
                }
            },
            ["required"] = new[] { "session" }
        }
    };

    private static readonly ClaudeToolDefinition _delegateTaskTool = new() {
        Name = DelegateTask,
        Description =
            "Escribe una instrucción en una sesión de herdr para que su agente la ejecute, como si el usuario la tecleara. " +
            "Solo funciona en sesiones writable. Siempre pide aprobación al usuario con botones antes de enviar. " +
            "Si la sesión está ocupada, la instrucción queda en cola. Cuando el agente termina (o pide un permiso), " +
            "el usuario recibe el aviso directamente; no hace falta que esperes ni que vuelvas a consultar.",
        InputSchema = new Dictionary<string, object> {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object> {
                ["session"] = SessionProperty(),
                ["instruction"] = new Dictionary<string, object> {
                    ["type"] = "string",
                    ["description"] = "Instrucción completa y autocontenida para el agente de esa sesión, en español."
                }
            },
            ["required"] = new[] { "session", "instruction" }
        }
    };

    private static readonly ClaudeToolDefinition _listDelegationsTool = new() {
        Name = ListDelegations,
        Description = "Lista las instrucciones que enviaste a sesiones de herdr y que siguen en curso: en cola, trabajando o esperando un permiso.",
        InputSchema = new Dictionary<string, object> {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object>()
        }
    };

    private static readonly ClaudeToolDefinition _closeSessionTool = new() {
        Name = CloseSession,
        Description =
            "Cierra la pestaña de herdr de una sesión (su terminal y su agente). Solo funciona en sesiones writable " +
            "y siempre pide aprobación con botones antes de cerrar.",
        InputSchema = new Dictionary<string, object> {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object> {
                ["session"] = SessionProperty()
            },
            ["required"] = new[] { "session" }
        }
    };

    private static readonly ClaudeToolDefinition _setPermissionModeTool = new() {
        Name = SetPermissionMode,
        Description =
            "Cambia el modo de permisos del Claude Code de una sesión writable: 'auto' (el agente aprueba solo sus acciones y no llegan botones) " +
            "o 'manual' (pide permiso y llegan botones). Úsala cuando el usuario quiera que una sesión trabaje sin pedirle aprobaciones, o al revés. " +
            "Siempre pide aprobación con botones. No funciona mientras la sesión espera un permiso.",
        InputSchema = new Dictionary<string, object> {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object> {
                ["session"] = SessionProperty(),
                ["mode"] = new Dictionary<string, object> {
                    ["type"] = "string",
                    ["enum"] = new[] { "auto", "manual" },
                    ["description"] = "Modo de destino."
                }
            },
            ["required"] = new[] { "session", "mode" }
        }
    };

    private static readonly ClaudeToolDefinition _createSessionTool = new() {
        Name = CreateSession,
        Description =
            "Abre una pestaña nueva en herdr con un agente Claude, opcionalmente con una primera instrucción. " +
            "La sesión nueva queda writable. Siempre pide aprobación con botones.",
        InputSchema = new Dictionary<string, object> {
            ["type"] = "object",
            ["properties"] = new Dictionary<string, object> {
                ["label"] = new Dictionary<string, object> {
                    ["type"] = "string",
                    ["description"] = "Nombre corto de la pestaña."
                },
                ["cwd"] = new Dictionary<string, object> {
                    ["type"] = "string",
                    ["description"] = "Carpeta de trabajo, absoluta o relativa a la carpeta permitida. Opcional."
                },
                ["instruction"] = new Dictionary<string, object> {
                    ["type"] = "string",
                    ["description"] = "Primera instrucción para el agente nuevo. Opcional."
                }
            },
            ["required"] = new[] { "label" }
        }
    };

    public static IReadOnlyList<ClaudeToolDefinition> For(bool allowCreateSessions) {
        List<ClaudeToolDefinition> tools = [_listSessionsTool, _readSessionTool, _delegateTaskTool, _listDelegationsTool, _closeSessionTool, _setPermissionModeTool];
        if(allowCreateSessions) {
            tools.Add(_createSessionTool);
        }

        return tools;
    }

    public static bool Handles(string toolName) {
        return toolName is ListSessions or ReadSession or DelegateTask or ListDelegations or CloseSession or CreateSession or SetPermissionMode;
    }

    public static bool RequiresApproval(string toolName) {
        return toolName is DelegateTask or CloseSession or CreateSession or SetPermissionMode;
    }

    public static async Task<string> DescribeForApprovalAsync(IHerdrDelegationCoordinator coordinator, IConversationScope scope, ClaudeToolCall call, CancellationToken cancellationToken) {
        scope.EnsureAllowed(call.Name);
        using var input = Parse(call.InputJson);
        var root = input.RootElement;
        return call.Name switch {
            DelegateTask => await coordinator.DescribeDelegationAsync(RequireSession(scope, call.Name, root), RequireString(root, "instruction"), cancellationToken),
            CloseSession => await coordinator.DescribeCloseAsync(RequireSession(scope, call.Name, root), cancellationToken),
            CreateSession => coordinator.DescribeCreate(RequireString(root, "label"), OptionalString(root, "cwd"), OptionalString(root, "instruction")),
            SetPermissionMode => await coordinator.DescribePermissionModeAsync(RequireSession(scope, call.Name, root), RequireMode(root), cancellationToken),
            _ => throw new InvalidOperationException($"'{call.Name}' no necesita aprobación.")
        };
    }

    public static async Task<string> ExecuteAsync(HerdrToolContext context, ClaudeToolCall call, CancellationToken cancellationToken) {
        context.Scope.EnsureAllowed(call.Name);
        return call.Name switch {
            ListSessions => await ListAsync(context.Manager, cancellationToken),
            ReadSession => await ReadAsync(context, call.InputJson, cancellationToken),
            DelegateTask => await DelegateAsync(context, call.InputJson, cancellationToken),
            ListDelegations => ListPending(context.Coordinator),
            CloseSession => await CloseAsync(context, call.InputJson, cancellationToken),
            CreateSession => await CreateAsync(context, call.InputJson, cancellationToken),
            SetPermissionMode => await SetModeAsync(context, call.InputJson, cancellationToken),
            _ => throw new InvalidOperationException($"Herramienta de herdr desconocida: '{call.Name}'.")
        };
    }

    private static async Task<string> ListAsync(IHerdrSessionManager manager, CancellationToken cancellationToken) {
        var radar = await manager.BuildRadarAsync(cancellationToken);
        var sessions = radar.Select(entry => new {
            number = entry.Session.Number,
            pane_id = entry.Session.Agent.PaneId,
            tab = entry.Session.TabLabel,
            title = entry.Session.Agent.Title,
            status = entry.Session.Agent.Status,
            writable = entry.Session.Writable,
            workspace_id = entry.Session.Agent.WorkspaceId,
            cwd = entry.Session.Agent.Cwd,
            recap = entry.Recap,
            tail = entry.Tail
        });

        return JsonSerializer.Serialize(new { count = radar.Count, sessions }, _jsonOptions);
    }

    private static async Task<string> ReadAsync(HerdrToolContext context, string? inputJson, CancellationToken cancellationToken) {
        var manager = context.Manager;
        using var input = Parse(inputJson);
        var root = input.RootElement;
        var selector = RequireSession(context.Scope, ReadSession, root);
        int? lines = root.TryGetProperty("lines", out var linesProp) && linesProp.ValueKind == JsonValueKind.Number && linesProp.TryGetInt32(out var parsedLines) ? parsedLines : null;

        var reading = await manager.ReadAsync(selector, lines, cancellationToken)
            ?? throw new InvalidOperationException($"No existe la sesión '{selector}' (o está fuera de la carpeta permitida). Revisa el radar con {ListSessions}.");

        return JsonSerializer.Serialize(new {
            number = reading.Session.Number,
            tab = reading.Session.TabLabel,
            title = reading.Session.Agent.Title,
            status = reading.Session.Agent.Status,
            lines = reading.Lines,
            truncated = reading.Truncated,
            text = reading.Text
        }, _jsonOptions);
    }

    private static async Task<string> DelegateAsync(HerdrToolContext context, string? inputJson, CancellationToken cancellationToken) {
        using var input = Parse(inputJson);
        var root = input.RootElement;
        var ticket = await context.Coordinator.DelegateAsync(RequireSession(context.Scope, DelegateTask, root), RequireString(root, "instruction"), context.Requester, cancellationToken);
        return JsonSerializer.Serialize(new {
            delegation_id = ticket.Id,
            session = ticket.Session.Number,
            name = ticket.Session.DisplayName,
            status = ticket.Queued ? "en cola" : "enviada",
            queue_position = ticket.Queued ? ticket.QueuePosition : 0,
            note = "El usuario recibirá un aviso cuando el agente termine o pida un permiso."
        }, _jsonOptions);
    }

    private static string ListPending(IHerdrDelegationCoordinator coordinator) {
        var pending = coordinator.ListActive().Select(d => new {
            delegation_id = d.Id,
            session = d.Number,
            name = d.SessionName,
            state = d.State,
            minutes = (int)d.Age.TotalMinutes,
            instruction = d.Instruction
        }).ToList();
        return JsonSerializer.Serialize(new { count = pending.Count, delegations = pending }, _jsonOptions);
    }

    private static async Task<string> CloseAsync(HerdrToolContext context, string? inputJson, CancellationToken cancellationToken) {
        using var input = Parse(inputJson);
        return await context.Coordinator.CloseSessionAsync(RequireSession(context.Scope, CloseSession, input.RootElement), cancellationToken);
    }

    private static async Task<string> CreateAsync(HerdrToolContext context, string? inputJson, CancellationToken cancellationToken) {
        using var input = Parse(inputJson);
        var root = input.RootElement;
        var created = await context.Coordinator.CreateSessionAsync(
            RequireString(root, "label"), OptionalString(root, "cwd"), OptionalString(root, "instruction"), context.Requester, cancellationToken);
        return JsonSerializer.Serialize(new {
            pane_id = created.PaneId,
            label = created.Label,
            cwd = created.Cwd,
            instruction_queued = created.QueuedDelegationId != null
        }, _jsonOptions);
    }

    private static async Task<string> SetModeAsync(HerdrToolContext context, string? inputJson, CancellationToken cancellationToken) {
        using var input = Parse(inputJson);
        var root = input.RootElement;
        return await context.Coordinator.SetPermissionModeAsync(RequireSession(context.Scope, SetPermissionMode, root), RequireMode(root), cancellationToken);
    }

    private static AgentPermissionMode RequireMode(JsonElement root) {
        return AgentPermissionModeReader.TryParse(OptionalString(root, "mode"), out var mode)
            ? mode
            : throw new InvalidOperationException("'mode' tiene que ser 'auto' o 'manual'.");
    }

    private static Dictionary<string, object> SessionProperty() {
        return new Dictionary<string, object> {
            ["type"] = "string",
            ["description"] = "Número de la sesión según el radar, o su pane_id (ej. 'w3:pD')."
        };
    }

    private static JsonDocument Parse(string? inputJson) {
        return JsonDocument.Parse(string.IsNullOrWhiteSpace(inputJson) ? "{}" : inputJson);
    }

    /// <summary>La sesión pedida, completada o acotada por el tema de origen (ver <see cref="IConversationScope"/>).</summary>
    private static string RequireSession(IConversationScope scope, string toolName, JsonElement root) {
        var selector = root.TryGetProperty("session", out var sessionProp)
            ? sessionProp.ValueKind == JsonValueKind.Number ? sessionProp.GetRawText() : sessionProp.GetString()
            : null;
        return scope.ResolveSession(toolName, selector);
    }

    private static string RequireString(JsonElement root, string name) {
        return OptionalString(root, name) ?? throw new InvalidOperationException($"Falta '{name}'.");
    }

    private static string? OptionalString(JsonElement root, string name) {
        var value = root.TryGetProperty(name, out var prop) && prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
