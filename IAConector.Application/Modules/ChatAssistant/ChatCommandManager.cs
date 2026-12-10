using System.Globalization;
using IAConector.Application.Modules.AgentMode;
using IAConector.Application.Modules.AgentSessions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Options;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using Maxxa.Shared.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatAssistant;

internal class ChatCommandManager : IChatCommandManager {

    private const string CommandNueva = "/nuevo";
    private const string CommandEstado = "/estado";
    private const string CommandAyuda = "/ayuda";
    private const string CommandHelp = "/help";
    private const string CommandQuienSoy = "/quiensoy";
    private const string CommandStart = "/start";
    private const string CommandMcp = "/mcp";
    private const string CommandAgente = "/agente";
    private const string CommandSesiones = "/sesiones";
    private const string CommandLeer = "/leer";
    private const string CommandModo = "/modo";

    /// <summary>Ruta fija del callback: tiene que coincidir con el redirect_uri registrado en el authorization server.</summary>
    private const string OAuthCallbackPath = "/api/v1/mcp/oauth-callback";

    private readonly IAgentSessionManager _sessionManager;
    private readonly IMcpServerManager _mcpServerManager;
    private readonly IMcpOAuthFlowCache _mcpOAuthFlowCache;
    private readonly IAgentModeManager _agentModeManager;
    private readonly IHerdrSessionManager _herdrSessionManager;
    private readonly IHerdrDelegationCoordinator _herdrCoordinator;
    private readonly McpOptions _mcpOptions;
    private readonly HerdrSessionsOptions _herdrOptions;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly ILogger<ChatCommandManager> _logger;

    public ChatCommandManager(
        IAgentSessionManager sessionManager,
        IMcpServerManager mcpServerManager,
        IMcpOAuthFlowCache mcpOAuthFlowCache,
        IAgentModeManager agentModeManager,
        IHerdrSessionManager herdrSessionManager,
        IHerdrDelegationCoordinator herdrCoordinator,
        IOptions<McpOptions> mcpOptions,
        IOptions<HerdrSessionsOptions> herdrOptions,
        ICurrentChatUser currentChatUser,
        ILogger<ChatCommandManager> logger) {
        _sessionManager = sessionManager;
        _mcpServerManager = mcpServerManager;
        _mcpOAuthFlowCache = mcpOAuthFlowCache;
        _agentModeManager = agentModeManager;
        _herdrSessionManager = herdrSessionManager;
        _herdrCoordinator = herdrCoordinator;
        _mcpOptions = mcpOptions.Value;
        _herdrOptions = herdrOptions.Value;
        _currentChatUser = currentChatUser;
        _logger = logger;
    }

    public bool IsCommand(string? text) {
        return ParseCommand(text) != null;
    }

    public async Task<string> ExecuteAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        var command = ParseCommand(message.Text);
        var channel = message.Channel.ToString();

        return command switch {
            CommandNueva => await StartNewSessionAsync(channel, message.ConversationId, cancellationToken),
            CommandEstado => await BuildStatusAsync(channel, message.ConversationId, cancellationToken),
            CommandQuienSoy => BuildWhoAmI(),
            CommandMcp => await ExecuteMcpAsync(GetCommandArguments(message.Text), cancellationToken),
            CommandAgente => await ExecuteAgentModeAsync(channel, message.ConversationId, GetCommandArguments(message.Text), cancellationToken),
            CommandSesiones => await ListHerdrSessionsAsync(cancellationToken),
            CommandLeer => await ReadHerdrSessionAsync(GetCommandArguments(message.Text), cancellationToken),
            CommandModo => await ExecutePermissionModeAsync(GetCommandArguments(message.Text), cancellationToken),
            _ => BuildHelp()
        };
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
                : $"No existe un MCP server llamado '{name}'. Mirá /mcp para ver los configurados.";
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
        _logger.LogInformation("/mcp connect {Name}: armando authorization url (redirect_uri={RedirectUri}, flowId={FlowId})", name, redirectUri, flowId);

        try {
            var prepared = await _mcpServerManager.PrepareOAuthAuthorizationAsync(name, redirectUri, flowId, cancellationToken);
            _mcpOAuthFlowCache.Store(flowId, name, prepared.CodeVerifier, redirectUri);
            _logger.LogInformation("/mcp connect {Name}: authorization url lista: {Url}", name, prepared.AuthorizationUrl);

            return string.Join("\n", [
                $"Abrí este link en un navegador (no en Telegram) para conectar '{name}':",
                prepared.AuthorizationUrl,
                "",
                "Vence en 10 minutos y sirve una sola vez."
            ]);
        } catch(InvalidOperationException ex) {
            _logger.LogError(ex, "/mcp connect {Name}: falló al preparar la autorización OAuth", name);
            return $"No se pudo iniciar la conexión OAuth de '{name}': {ex.Message}";
        }
    }

    private static string BuildHelp() {
        return string.Join("\n", [
            "*Comandos disponibles*",
            "",
            "*Conversación*",
            "/nuevo — cierra la conversación actual y empieza sin contexto previo",
            "/estado — mensajes, modelo y tokens consumidos de la conversación",
            "/quiensoy — tu identidad y rol",
            "",
            "*Herramientas conectadas*",
            "/mcp — lista los servers MCP remotos (Linear, etc.) y si están prendidos",
            "/mcp on <nombre> · /mcp off <nombre> — prender/apagar uno (sólo owner)",
            "/mcp connect <nombre> — conectar uno nuevo por OAuth (sólo owner)",
            "",
            "*Modo agente*",
            "/agente — ver si está prendido o apagado",
            "/agente on — prende: cada mensaje que mandes desde ahora lo procesa Claude Code local, con acceso amplio a la máquina y a lo que tengas conectado ahí (Gmail, Linear, archivos, etc.) — sólo owner",
            "/agente off — vuelve al chat normal (más rápido, sin ese acceso amplio) — sólo owner",
            "",
            "*Sesiones de herdr*",
            "/sesiones — lista las sesiones de agentes abiertas en herdr y su estado (solo owner)",
            "/leer <número> [líneas] — muestra lo último de la pantalla de una sesión, sin escribirle nada (solo owner)",
            "/modo <número> [auto|manual] — ve o cambia el modo de permisos de una sesión writable: en auto el agente no te pide aprobaciones (solo owner)",
            "",
            "*Ayuda*",
            "/ayuda o /help — este mensaje",
            "",
            "Cualquier otro mensaje va al asistente, que recuerda los turnos anteriores y también puede pedirte tareas de código sobre este repo si hace falta."
        ]);
    }

    /// <summary>Texto después del token del comando (y del <c>@bot</c> si venía en un grupo).</summary>
    private static string GetCommandArguments(string? text) {
        if(string.IsNullOrWhiteSpace(text)) {
            return string.Empty;
        }

        var trimmed = text.Trim();
        var spaceIndex = trimmed.IndexOfAny([' ', '\n', '\r', '\t']);
        return spaceIndex < 0 ? string.Empty : trimmed[(spaceIndex + 1)..].Trim();
    }

    /// <summary>
    /// Normaliza el comando: Telegram manda <c>/nuevo@mi_bot</c> en los grupos,
    /// y el sufijo tiene que salir antes de comparar.
    /// </summary>
    private static string? ParseCommand(string? text) {
        if(string.IsNullOrWhiteSpace(text)) {
            return null;
        }

        var trimmed = text.Trim();
        if(!trimmed.StartsWith('/')) {
            return null;
        }

        var token = trimmed.Split((char[])[' ', '\n', '\r', '\t'], 2)[0];
        var atIndex = token.IndexOf('@');
        if(atIndex > 0) {
            token = token[..atIndex];
        }

        token = token.ToLowerInvariant();
        return token switch {
            CommandNueva or CommandEstado or CommandAyuda or CommandHelp or CommandQuienSoy or CommandStart or CommandMcp or CommandAgente or CommandSesiones or CommandLeer or CommandModo => token,
            _ => null
        };
    }
}
