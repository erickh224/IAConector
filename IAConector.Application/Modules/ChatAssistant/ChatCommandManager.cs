using System.Globalization;
using IAConector.Application.Modules.AgentSessions;
using IAConector.Application.Modules.Mcp;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using Maxxa.Shared.Abstractions.Chat.Models;

namespace IAConector.Application.Modules.ChatAssistant;

internal class ChatCommandManager : IChatCommandManager {

    private const string CommandNueva = "/nuevo";
    private const string CommandEstado = "/estado";
    private const string CommandAyuda = "/ayuda";
    private const string CommandQuienSoy = "/quiensoy";
    private const string CommandStart = "/start";
    private const string CommandMcp = "/mcp";

    private readonly IAgentSessionManager _sessionManager;
    private readonly IMcpServerManager _mcpServerManager;
    private readonly ICurrentChatUser _currentChatUser;

    public ChatCommandManager(IAgentSessionManager sessionManager, IMcpServerManager mcpServerManager, ICurrentChatUser currentChatUser) {
        _sessionManager = sessionManager;
        _mcpServerManager = mcpServerManager;
        _currentChatUser = currentChatUser;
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
            return "No tenés permiso para ver esto.";
        }

        var parts = arguments.Split((char[])[' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries);
        var action = parts.Length > 0 ? parts[0].ToLowerInvariant() : null;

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
            $"{(s.Enabled ? "🟢" : "⚪")} {s.Name} — {s.Url} {(s.HasCredential ? "(con credencial)" : "(sin credencial)")}"));
        lines.Add("");
        lines.Add("/mcp on <nombre> · /mcp off <nombre>");
        return string.Join("\n", lines);
    }

    private static string BuildHelp() {
        return string.Join("\n", [
            "*Comandos disponibles*",
            "/nuevo — cierra la conversación actual y empieza sin contexto previo",
            "/estado — mensajes, modelo y tokens consumidos de la conversación",
            "/quiensoy — tu identidad y rol",
            "/mcp — servers MCP conectados (Linear, etc.)",
            "/ayuda — esta ayuda",
            "",
            "Cualquier otro mensaje va al asistente, que recuerda los turnos anteriores."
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
            CommandNueva or CommandEstado or CommandAyuda or CommandQuienSoy or CommandStart or CommandMcp => token,
            _ => null
        };
    }
}
