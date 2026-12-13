using System.Globalization;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatCommands;

internal class ChatCommandManager : IChatCommandManager {

    private readonly IHerdrSessionManager _herdrSessionManager;
    private readonly IHerdrDelegationCoordinator _herdrCoordinator;
    private readonly IConversationScopeResolver _scopeResolver;
    private readonly IAgentSessionCommandManager _agentCommands;
    private readonly IAgentSessionCreationManager _sessionCreator;
    private readonly IUnboundTopicManager _unboundTopics;
    private readonly IAccessAdminManager _accessAdmin;
    private readonly TopicScreenSettings _screenSettings;
    private readonly HerdrSessionsOptions _herdrOptions;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly ILogger<ChatCommandManager> _logger;

    public ChatCommandManager(
        IHerdrSessionManager herdrSessionManager,
        IHerdrDelegationCoordinator herdrCoordinator,
        IConversationScopeResolver scopeResolver,
        IAgentSessionCommandManager agentCommands,
        IAgentSessionCreationManager sessionCreator,
        IUnboundTopicManager unboundTopics,
        IAccessAdminManager accessAdmin,
        TopicScreenSettings screenSettings,
        IOptions<HerdrSessionsOptions> herdrOptions,
        ICurrentChatUser currentChatUser,
        ILogger<ChatCommandManager> logger) {
        _herdrSessionManager = herdrSessionManager;
        _herdrCoordinator = herdrCoordinator;
        _scopeResolver = scopeResolver;
        _agentCommands = agentCommands;
        _sessionCreator = sessionCreator;
        _unboundTopics = unboundTopics;
        _accessAdmin = accessAdmin;
        _screenSettings = screenSettings;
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

        return command.Name switch {
            BotCommandCatalog.Nuevo when inSessionTopic => await _agentCommands.ExecuteAsync(BotCommandCatalog.Limpiar, arguments, message, topic, cancellationToken),
            BotCommandCatalog.Nuevo => await _unboundTopics.TryCreateHereAsync(arguments, message, cancellationToken)
                ?? await _sessionCreator.CreateAsync(arguments, message, cancellationToken),
            BotCommandCatalog.QuienSoy => ChatCommandResult.Text(BuildWhoAmI()),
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
        return _unboundTopics.Handles(callbackData)
            ? _unboundTopics.HandleButtonAsync(presser, callbackData, cancellationToken)
            : _agentCommands.HandleButtonAsync(presser, callbackData, cancellationToken);
    }

    private async Task<SessionConversationScope?> ResolveSessionTopicAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        if(message.ThreadId == null || !_herdrOptions.Enabled || !_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return null;
        }

        return await _scopeResolver.ResolveAsync(message, cancellationToken);
    }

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
        lines.Add("✏️ = puedo escribirle: lo que mandes en el tema de esa sesión le llega al agente.");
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
}