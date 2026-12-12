using System.Globalization;
using IAConector.Application.Modules.AgentMode;
using IAConector.Application.Modules.AgentSessions;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Options;
using IAConector.Application.Services.Http;
using IAConector.Application.Services.Hosting;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatAssistant;

internal class ChatCommandManager : IChatCommandManager {

    /// <summary>Ruta fija del callback: tiene que coincidir con el redirect_uri registrado en el authorization server.</summary>
    private const string OAuthCallbackPath = "/api/v1/mcp/oauth-callback";

    private readonly IAgentSessionManager _sessionManager;
    private readonly IMcpServerManager _mcpServerManager;
    private readonly IMcpOAuthFlowCache _mcpOAuthFlowCache;
    private readonly IInboundHttpGate _httpGate;
    private readonly IAgentModeManager _agentModeManager;
    private readonly IHerdrSessionManager _herdrSessionManager;
    private readonly IHerdrDelegationCoordinator _herdrCoordinator;
    private readonly IConversationScopeResolver _scopeResolver;
    private readonly IAgentSessionCommandManager _agentCommands;
    private readonly IAgentSessionCreationManager _sessionCreator;
    private readonly IAccessAdminManager _accessAdmin;
    private readonly TopicScreenSettings _screenSettings;
    private readonly McpOptions _mcpOptions;
    private readonly HerdrSessionsOptions _herdrOptions;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly ILogger<ChatCommandManager> _logger;

    public ChatCommandManager(
        IAgentSessionManager sessionManager,
        IMcpServerManager mcpServerManager,
        IMcpOAuthFlowCache mcpOAuthFlowCache,
        IInboundHttpGate httpGate,
        IAgentModeManager agentModeManager,
        IHerdrSessionManager herdrSessionManager,
        IHerdrDelegationCoordinator herdrCoordinator,
        IConversationScopeResolver scopeResolver,
        IAgentSessionCommandManager agentCommands,
        IAgentSessionCreationManager sessionCreator,
        IAccessAdminManager accessAdmin,
        TopicScreenSettings screenSettings,
        IOptions<McpOptions> mcpOptions,
        IOptions<HerdrSessionsOptions> herdrOptions,
        ICurrentChatUser currentChatUser,
        ILogger<ChatCommandManager> logger) {
        _sessionManager = sessionManager;
        _mcpServerManager = mcpServerManager;
        _mcpOAuthFlowCache = mcpOAuthFlowCache;
        _httpGate = httpGate;
        _agentModeManager = agentModeManager;
        _herdrSessionManager = herdrSessionManager;
        _herdrCoordinator = herdrCoordinator;
        _scopeResolver = scopeResolver;
        _agentCommands = agentCommands;
        _sessionCreator = sessionCreator;
        _accessAdmin = accessAdmin;
        _screenSettings = screenSettings;
        _mcpOptions = mcpOptions.Value;
        _herdrOptions = herdrOptions.Value;
        _currentChatUser = currentChatUser;
        _logger = logger;
    }

    public async Task<ChatCommandResult> TryExecuteAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        if(!ChatCommandText.TryParse(message.Text, out var name, out var arguments)) {
            return ChatCommandResult.NotCommand;
        }

        var topic = await ResolveSessionTopicAsync(message, cancellationToken);
        var inSessionTopic = topic != null && _herdrOptions.DirectTopicMessages;
        var command = BotCommandCatalog.Find(name, inSessionTopic);
        if(command == null) {
            return ChatCommandResult.NotCommand;
        }

        var channel = message.Channel.ToString();
        return command.Name switch {
            BotCommandCatalog.Nuevo when inSessionTopic => await _agentCommands.ExecuteAsync(BotCommandCatalog.Limpiar, arguments, message, topic, cancellationToken),
            BotCommandCatalog.Nuevo when arguments.Length > 0 => await _sessionCreator.CreateAsync(arguments, message, cancellationToken),
            BotCommandCatalog.Nuevo => ChatCommandResult.Text(await StartNewSessionAsync(channel, message.ConversationId, cancellationToken)),
            BotCommandCatalog.Estado => ChatCommandResult.Text(await BuildStatusAsync(channel, message.ConversationId, cancellationToken)),
            BotCommandCatalog.QuienSoy => ChatCommandResult.Text(BuildWhoAmI()),
            BotCommandCatalog.Mcp => ChatCommandResult.Text(await ExecuteMcpAsync(arguments, cancellationToken)),
            BotCommandCatalog.Agente => ChatCommandResult.Text(await ExecuteAgentModeAsync(channel, message.ConversationId, arguments, cancellationToken)),
            BotCommandCatalog.Sesiones => ChatCommandResult.Text(await ListHerdrSessionsAsync(cancellationToken)),
            BotCommandCatalog.Leer => ChatCommandResult.Text(await ReadHerdrSessionAsync(WithTopicScreen(arguments, topic, message.ConversationId), cancellationToken)),
            BotCommandCatalog.Modo => ChatCommandResult.Text(await ExecutePermissionModeAsync(WithTopicSessionForMode(arguments, topic), cancellationToken)),
            BotCommandCatalog.Acceso => await _accessAdmin.ExecuteAsync(arguments, message, cancellationToken),
            BotCommandCatalog.Ayuda => ChatCommandResult.Text(ChatCommandHelp.Build(inSessionTopic, _currentChatUser.IsAtLeast(ChatRoles.Owner))),
            BotCommandCatalog.Version => ChatCommandResult.Text(AppVersion.Banner),
            _ => await _agentCommands.ExecuteAsync(command.Name, arguments, message, topic, cancellationToken)
        };
    }

    public Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default) {
        return _agentCommands.HandleButtonAsync(presser, callbackData, cancellationToken);
    }

    /// <summary>El tema de una sesión desde el que se escribió; null en General, en el chat privado o si quien escribe no puede usar herdr.</summary>
    private async Task<SessionConversationScope?> ResolveSessionTopicAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        if(message.ThreadId == null || !_herdrOptions.Enabled || !_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return null;
        }

        return await _scopeResolver.ResolveAsync(message, cancellationToken) as SessionConversationScope;
    }

    /// <summary>/leer sin nada en un tema: su sesión, con las líneas fijadas en ese tema con /monitor si las hay.</summary>
    private string WithTopicScreen(string arguments, SessionConversationScope? topic, string conversationId) {
        if(topic == null || arguments.Length > 0) {
            return arguments;
        }

        return _screenSettings.LinesFor(conversationId) is { } lines ? $"{topic.Selector} {lines}" : topic.Selector;
    }

    private static string WithTopicSessionForMode(string arguments, SessionConversationScope? topic) {
        if(topic == null) {
            return arguments;
        }

        var first = arguments.Split((char[])[' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return first == null || AgentPermissionModeReader.TryParse(first, out _) ? $"{topic.Selector} {arguments}".Trim() : arguments;
    }

    private async Task<string> StartNewSessionAsync(string channel, string conversationId, CancellationToken cancellationToken) {
        var closed = await _sessionManager.CloseActiveAsync(channel, conversationId, AgentSessionClosedReason.UserCommand, cancellationToken);
        return closed == null
            ? "Listo, empezamos de cero. No había una conversación abierta."
            : $"Conversación cerrada ({closed.MessageCount} mensajes). La próxima consulta arranca sin contexto previo.";
    }

    private async Task<string> BuildStatusAsync(string channel, string conversationId, CancellationToken cancellationToken) {
        var session = await _sessionManager.GetActiveAsync(channel, conversationId, cancellationToken);
        if(session == null) {
            return "No hay una conversación abierta. La próxima consulta abre una.";
        }

        var culture = CultureInfo.InvariantCulture;
        var lines = new List<string> {
            "*Estado de la conversación*",
            $"Mensajes: {session.MessageCount}",
            $"Modelo: {session.Model ?? "(default)"}",
            $"Tokens entrada: {session.TotalInputTokens.ToString("N0", culture)}",
            $"Tokens salida: {session.TotalOutputTokens.ToString("N0", culture)}",
            $"Tokens leídos de caché: {session.TotalCacheReadTokens.ToString("N0", culture)}",
            $"Inicio: {session.CreatedAt:yyyy-MM-dd HH:mm} UTC",
            $"Última actividad: {session.LastActivityAt?.ToString("yyyy-MM-dd HH:mm") ?? "-"} UTC",
            $"Rol: {_currentChatUser.Role}"
        };

        return string.Join("\n", lines);
    }

    private string BuildWhoAmI() {
        if(!_currentChatUser.IsAuthenticated) {
            return "No estás identificado.";
        }

        return string.Join("\n", [
            $"Canal: {_currentChatUser.Channel}",
            $"Id: {_currentChatUser.ExternalUserId}",
            $"Nombre: {_currentChatUser.DisplayName ?? "-"}",
            $"Rol: {_currentChatUser.Role}",
            $"Conversación: {_currentChatUser.ConversationId} ({(_currentChatUser.IsGroupConversation ? "grupo" : "directa")})"
        ]);
    }

    private async Task<string> ExecuteMcpAsync(string arguments, CancellationToken cancellationToken) {
        if(!_currentChatUser.IsAtLeast(ChatRoles.Operator)) {
            return "No tienes permiso para ver esto.";
        }

        var parts = arguments.Split((char[])[' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries);
        var action = parts.Length > 0 ? parts[0].ToLowerInvariant() : null;

        if(action == "connect") {
            if(!_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
                return "Sólo el owner puede conectar servers MCP.";
            }

            var name = parts.Length > 1 ? parts[1].Trim() : null;
            if(string.IsNullOrWhiteSpace(name)) {
                return "Uso: /mcp connect <nombre>";
            }

            return await StartOAuthConnectAsync(name, cancellationToken);
        }

        if(action is "on" or "off") {
            if(!_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
                return "Sólo el owner puede prender o apagar servers MCP.";
            }

            var name = parts.Length > 1 ? parts[1].Trim() : null;
            if(string.IsNullOrWhiteSpace(name)) {
                return $"Uso: /mcp {action} <nombre>";
            }

            var enabled = action == "on";
            var updated = await _mcpServerManager.SetEnabledAsync(name, enabled, cancellationToken);
            return updated
                ? $"MCP '{name}' {(enabled ? "habilitado" : "deshabilitado")}."
                : $"No existe un MCP server llamado '{name}'. Mira /mcp para ver los configurados.";
        }

        var servers = await _mcpServerManager.ListAsync(cancellationToken);
        if(servers.Count == 0) {
            return "No hay servers MCP configurados. Se agregan por config (Mcp:Servers), no por chat.";
        }

        var lines = new List<string> { "*Servers MCP*" };
        lines.AddRange(servers.Select(s =>
            $"{(s.Enabled ? "🟢" : "⚪")} {s.Name} — {s.Url} {(s.NeedsReconnect ? "(hay que reconectarlo)" : s.HasCredential ? "(con credencial)" : "(sin credencial)")}"));
        lines.Add("");
        lines.Add("/mcp on <nombre> · /mcp off <nombre> · /mcp connect <nombre>");
        return string.Join("\n", lines);
    }

    private async Task<string> ExecuteAgentModeAsync(string channel, string conversationId, string arguments, CancellationToken cancellationToken) {
        if(!_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return "Sólo el owner puede prender el modo agente.";
        }

        var action = arguments.Trim().ToLowerInvariant();
        if(action is "on" or "off") {
            var enabled = action == "on";
            await _agentModeManager.SetEnabledAsync(channel, conversationId, enabled, cancellationToken);
            return enabled
                ? "🤖 Modo agente *prendido*. Cada mensaje que mandes desde ahora lo procesa Claude Code local, con acceso amplio a tu máquina (no sólo lectura). /agente off para volver al chat normal."
                : "Modo agente apagado. Volviste al chat normal.";
        }

        var isEnabled = await _agentModeManager.IsEnabledAsync(channel, conversationId, cancellationToken);
        return string.Join("\n", [
            $"Modo agente: {(isEnabled ? "🤖 prendido" : "⚪ apagado")}.",
            "/agente on · /agente off"
        ]);
    }

    private async Task<string> ListHerdrSessionsAsync(CancellationToken cancellationToken) {
        var denied = CheckHerdrAccess();
        if(denied != null) {
            return denied;
        }

        IReadOnlyList<HerdrSession> sessions;
        try {
            sessions = await _herdrSessionManager.ListAsync(cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "/sesiones: no se pudo consultar herdr");
            return $"No pude consultar herdr: {ex.Message}";
        }

        if(sessions.Count == 0) {
            return "No hay sesiones de herdr dentro de la carpeta permitida.";
        }

        var lines = new List<string> { $"Sesiones de herdr ({sessions.Count})", "" };
        lines.AddRange(sessions.Select(session =>
            $"{session.Number}. {StatusIcon(session.Agent.Status)} {session.DisplayName} · {session.Agent.Title} · {StatusLabel(session.Agent.Status)}{(session.Writable ? " · ✏️" : string.Empty)}"));
        lines.Add("");
        lines.Add("/leer <número> para ver su pantalla (opcional: /leer <número> <líneas>).");
        lines.Add("✏️ = puedo escribir en ella si me pides delegarle una tarea.");
        return string.Join("\n", lines);
    }

    private async Task<string> ReadHerdrSessionAsync(string arguments, CancellationToken cancellationToken) {
        var denied = CheckHerdrAccess();
        if(denied != null) {
            return denied;
        }

        var parts = arguments.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length == 0) {
            return "Uso: /leer <número> [líneas]. Mira los números con /sesiones.";
        }

        int? lines = null;
        if(parts.Length > 1) {
            if(!int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedLines)) {
                return "Las líneas tienen que ser un número. Ejemplo: /leer 3 80";
            }
            lines = parsedLines;
        }

        HerdrSessionReading? reading;
        try {
            reading = await _herdrSessionManager.ReadAsync(parts[0], lines, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "/leer {Selector}: no se pudo leer la sesión de herdr", parts[0]);
            return $"No pude leer la sesión: {ex.Message}";
        }

        if(reading == null) {
            return $"No encontré la sesión '{parts[0]}'. Mira los números con /sesiones.";
        }

        var header = $"{reading.Session.Number}. {reading.Session.Agent.Title} · {StatusLabel(reading.Session.Agent.Status)} · últimas {reading.Lines} líneas";
        if(reading.Truncated) {
            header += " (recortado, se muestra el final)";
        }

        var body = string.IsNullOrWhiteSpace(reading.Text) ? "(pantalla vacía)" : reading.Text;
        return $"{header}\n\n{body}";
    }

    private async Task<string> ExecutePermissionModeAsync(string arguments, CancellationToken cancellationToken) {
        var denied = CheckHerdrAccess();
        if(denied != null) {
            return denied;
        }

        var parts = arguments.Split((char[])[' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length == 0) {
            return "Uso: /modo <número> para ver el modo de permisos de una sesión, o /modo <número> auto|manual para cambiarlo. Mira los números con /sesiones.";
        }

        try {
            if(parts.Length == 1) {
                var current = await _herdrCoordinator.GetPermissionModeAsync(parts[0], cancellationToken);
                var number = parts[0].TrimStart('#');
                return $"La sesión {number} está en modo {AgentPermissionModeReader.Label(current)}.\n/modo {number} auto · /modo {number} manual";
            }

            if(!AgentPermissionModeReader.TryParse(parts[1], out var target)) {
                return "El modo tiene que ser auto o manual. Ejemplo: /modo 9 auto";
            }

            return await _herdrCoordinator.SetPermissionModeAsync(parts[0], target, cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "/modo {Arguments}: no se pudo consultar o cambiar el modo", arguments);
            return $"No pude cambiar el modo: {ex.Message}";
        }
    }

    private string? CheckHerdrAccess() {
        if(!_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return "Solo el owner puede ver las sesiones de herdr.";
        }

        return _herdrOptions.Enabled
            ? null
            : "La integración con herdr está apagada (Herdr:Enabled).";
    }

    private static string StatusIcon(string status) {
        return status switch {
            "working" => "⏳",
            "idle" or "done" => "💤",
            "blocked" => "⏸️",
            _ => "❔"
        };
    }

    private static string StatusLabel(string status) {
        return status switch {
            "working" => "trabajando",
            "idle" => "libre",
            "done" => "terminó",
            "blocked" => "esperando un permiso",
            "" => "sin estado",
            _ => status
        };
    }

    private async Task<string> StartOAuthConnectAsync(string name, CancellationToken cancellationToken) {
        if(string.IsNullOrWhiteSpace(_mcpOptions.PublicBaseUrl)) {
            return "Falta configurar Mcp:PublicBaseUrl (la URL pública/local del bot) antes de poder conectar por OAuth.";
        }

        var redirectUri = $"{_mcpOptions.PublicBaseUrl.TrimEnd('/')}{OAuthCallbackPath}";
        var flowId = _mcpOAuthFlowCache.NewFlowId();
        var gateKey = IMcpOAuthFlowCache.HttpGateKey(flowId);
        _logger.LogInformation("/mcp connect {Name}: armando authorization url (redirect_uri={RedirectUri})", name, redirectUri);
        if(!await _httpGate.HoldAsync(gateKey, IMcpOAuthFlowCache.FlowTtl, cancellationToken)) {
            return "No pude abrir el puerto local que recibe la respuesta de la conexión. Revisa el log del bot.";
        }

        try {
            var prepared = await _mcpServerManager.PrepareOAuthAuthorizationAsync(name, redirectUri, flowId, cancellationToken);
            _mcpOAuthFlowCache.Store(flowId, name, prepared.CodeVerifier, redirectUri);

            return string.Join("\n", [
                $"Abre este link en un navegador (no en Telegram) para conectar '{name}':",
                prepared.AuthorizationUrl,
                "",
                "Vence en 10 minutos y sirve una sola vez."
            ]);
        } catch(InvalidOperationException ex) {
            _httpGate.Release(gateKey);
            _logger.LogError(ex, "/mcp connect {Name}: falló al preparar la autorización OAuth", name);
            return $"No se pudo iniciar la conexión OAuth de '{name}': {ex.Message}";
        }
    }
}
