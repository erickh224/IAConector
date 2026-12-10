using System.Globalization;
using System.Text.RegularExpressions;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatCommands;

/// <summary>
/// Comandos sobre la sesión de un agente. Piden lo mismo que escribirle en su tema: ser owner con herdr activo y que
/// la sesión sea writable (salvo los que solo leen). La sesión se nombra ante herdr por su terminal; un tema cerrado
/// no actúa sobre ninguna. Las respuestas a un permiso se deciden después de releer la pantalla, no con lo que se
/// vio antes.
/// </summary>
internal sealed partial class AgentSessionCommandManager : IAgentSessionCommandManager {

    private const int PermissionScreenLines = 40;
    private const long TranscriptTailBytes = 8 * 1024 * 1024;
    private const int MaxLastAnswerChars = 44_000;

    private readonly IHerdrSessionManager _sessions;
    private readonly IHerdrClient _herdrClient;
    private readonly TopicScreenSettings _screenSettings;
    private readonly ClaudeTranscriptLocator _transcripts;
    private readonly HerdrSessionsOptions _options;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly ILogger<AgentSessionCommandManager> _logger;

    public AgentSessionCommandManager(
        IHerdrSessionManager sessions,
        IHerdrClient herdrClient,
        TopicScreenSettings screenSettings,
        ClaudeTranscriptLocator transcripts,
        IOptions<HerdrSessionsOptions> options,
        ICurrentChatUser currentChatUser,
        ILogger<AgentSessionCommandManager> logger) {
        _sessions = sessions;
        _herdrClient = herdrClient;
        _screenSettings = screenSettings;
        _transcripts = transcripts;
        _options = options.Value;
        _currentChatUser = currentChatUser;
        _logger = logger;
    }

    public async Task<ChatCommandResult> ExecuteAsync(string command, string arguments, InboundChatMessage message, SessionConversationScope? topic, CancellationToken cancellationToken = default) {
        var denied = CheckAccess();
        if(denied != null) {
            return ChatCommandResult.Text(denied);
        }

        if(command == BotCommandCatalog.Monitor) {
            return ChatCommandResult.Text(SetScreenLines(message.ConversationId, arguments));
        }

        var target = await ResolveTargetAsync(command, arguments, topic, cancellationToken);
        if(target.Error != null) {
            return ChatCommandResult.Text(target.Error);
        }

        var session = target.Session!;
        try {
            return command switch {
                BotCommandCatalog.Si => ChatCommandResult.Text(await AnswerPermissionAsync(session, yes: true, cancellationToken)),
                BotCommandCatalog.No => ChatCommandResult.Text(await AnswerPermissionAsync(session, yes: false, cancellationToken)),
                BotCommandCatalog.Parar => ChatCommandResult.Text(await StopAsync(session, cancellationToken)),
                BotCommandCatalog.Teclas => ChatCommandResult.Text(await SendKeysAsync(session, target.Rest, cancellationToken)),
                BotCommandCatalog.Pantalla => ChatCommandResult.Text(await ReadScreenAsync(session, message.ConversationId, cancellationToken)),
                BotCommandCatalog.Ultimo => ChatCommandResult.Text(await LastAnswerAsync(session, message.ConversationId, inTopic: topic != null, cancellationToken)),
                _ => ChatCommandResult.NotCommand
            };
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "/{Command}: herdr falló con la sesión {Session}", command, session.Key);
            return ChatCommandResult.Text($"⚠️ No pude hablar con herdr: {ex.Message}");
        }
    }

    private string? CheckAccess() {
        if(!_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return "Solo el owner puede manejar las sesiones de herdr.";
        }

        return _options.Enabled ? null : "La integración con herdr está apagada (Herdr:Enabled).";
    }

    private static bool NeedsWritable(string command) {
        return command != BotCommandCatalog.Ultimo;
    }

    private async Task<SessionTarget> ResolveTargetAsync(string command, string arguments, SessionConversationScope? topic, CancellationToken cancellationToken) {
        string selector;
        string rest;
        if(topic != null) {
            if(topic.IsClosed) {
                return SessionTarget.Fail($"⚠️ La sesión «{topic.Name}» está cerrada: este tema ya no actúa sobre ella.");
            }

            if(topic.Number == null) {
                return SessionTarget.Fail($"⚠️ No encuentro abierta la sesión «{topic.Name}» en herdr.");
            }

            selector = topic.Selector;
            rest = arguments;
        } else {
            var parts = arguments.Split((char[])[' ', '\t', '\n'], 2, StringSplitOptions.RemoveEmptyEntries);
            if(parts.Length == 0) {
                return SessionTarget.Fail($"Uso: /{command} <número>. Mira los números con /sesiones, o escríbelo sin número en el tema de la sesión.");
            }

            selector = parts[0].TrimStart('#');
            rest = parts.Length > 1 ? parts[1].Trim() : string.Empty;
        }

        HerdrSession? session;
        try {
            session = await _sessions.FindAsync(selector, cancellationToken);
        } catch(InvalidOperationException ex) {
            return SessionTarget.Fail($"⚠️ No pude consultar herdr: {ex.Message}");
        }

        if(session == null) {
            return SessionTarget.Fail(topic != null
                ? $"⚠️ No encuentro abierta la sesión «{topic.Name}» en herdr."
                : $"No encontré la sesión '{selector}'. Mira los números con /sesiones.");
        }

        if(NeedsWritable(command) && !session.Writable) {
            return SessionTarget.Fail($"La sesión #{session.Number} · {session.DisplayName} es de solo lectura.");
        }

        return new SessionTarget(session, rest, null);
    }

    /// <summary>Sí: la opción que dice Yes/Sí o, si no hay, la primera. No: la que dice No o, si no hay, la última.</summary>
    private async Task<string> AnswerPermissionAsync(HerdrSession session, bool yes, CancellationToken cancellationToken) {
        if(!string.Equals(session.Agent.Status, HerdrAgentStatus.Blocked, StringComparison.OrdinalIgnoreCase)) {
            return $"«{session.DisplayName}» no está esperando una respuesta.";
        }

        var screen = await _herdrClient.ReadAsync(session.Agent.PaneId, PermissionScreenLines, HerdrReadSource.Visible, cancellationToken);
        var prompt = AgentTurnReader.ReadPermissionPrompt(screen);
        if(prompt == null) {
            return $"No reconozco las opciones en la pantalla de «{session.DisplayName}». Mírala con /pantalla y responde con /k.";
        }

        var option = yes
            ? prompt.Options.FirstOrDefault(o => YesPattern().IsMatch(o.Label)) ?? prompt.Options[0]
            : prompt.Options.FirstOrDefault(o => NoPattern().IsMatch(o.Label)) ?? prompt.Options[^1];
        await _herdrClient.SendKeysAsync(session.Agent.PaneId, [option.Key], cancellationToken);
        return $"▶️ Respondí «{option.Key}. {option.Label}» en «{session.DisplayName}».";
    }

    private async Task<string> StopAsync(HerdrSession session, CancellationToken cancellationToken) {
        await _herdrClient.SendKeysAsync(session.Agent.PaneId, ["esc"], cancellationToken);
        return $"⏹️ Le mandé Esc a «{session.DisplayName}».";
    }

    private async Task<string> SendKeysAsync(HerdrSession session, string text, CancellationToken cancellationToken) {
        if(!AgentKeys.TryParse(text, out var keys, out var rejected)) {
            return rejected == null
                ? $"Uso: /k <teclas>. Por ejemplo: /k 2, /k down enter. Teclas: {AgentKeys.Listed}."
                : $"No mando «{rejected}»: solo {AgentKeys.Listed}.";
        }

        if(keys.Count > AgentKeys.MaxPerCommand) {
            return $"Máximo {AgentKeys.MaxPerCommand} teclas por vez.";
        }

        await _herdrClient.SendKeysAsync(session.Agent.PaneId, keys, cancellationToken);
        return $"⌨️ Mandé {string.Join(" ", keys)} a «{session.DisplayName}».";
    }

    private async Task<string> ReadScreenAsync(HerdrSession session, string conversationId, CancellationToken cancellationToken) {
        var lines = _screenSettings.LinesFor(conversationId) ?? _options.DefaultReadLines;
        var reading = await _sessions.ReadAsync(session.Key, lines, cancellationToken);
        if(reading == null) {
            return $"⚠️ «{session.DisplayName}» ya no está abierta.";
        }

        var header = $"{StatusIcon(reading.Session.Agent.Status)} {reading.Session.DisplayName} · últimas {reading.Lines} líneas{(reading.Truncated ? " (recortado)" : string.Empty)}";
        var body = string.IsNullOrWhiteSpace(reading.Text) ? "(pantalla vacía)" : reading.Text;
        return $"{header}\n\n{body}";
    }

    /// <summary>
    /// La última respuesta terminada, entera, desde el transcript (solo se leen sus últimos 8 MB). Si el agente está a
    /// mitad de un turno, es la del turno anterior. Sin transcript se muestra la pantalla.
    /// </summary>
    private async Task<string> LastAnswerAsync(HerdrSession session, string conversationId, bool inTopic, CancellationToken cancellationToken) {
        var turn = ReadLastAnswer(session);
        if(turn == null) {
            return $"No encontré la última respuesta en el transcript; te muestro la pantalla.\n\n{await ReadScreenAsync(session, conversationId, cancellationToken)}";
        }

        var answer = turn.Answer.Length > MaxLastAnswerChars ? $"{turn.Answer[..MaxLastAnswerChars].TrimEnd()}\n\n(respuesta truncada)" : turn.Answer;
        var footer = ClaudeTranscript.Footer(turn);
        var header = inTopic ? string.Empty : $"🔁 Última respuesta de «{session.DisplayName}»\n\n";
        return footer.Length > 0 ? $"{header}{answer}\n\n{footer}" : $"{header}{answer}";
    }

    private ClaudeTranscriptTurn? ReadLastAnswer(HerdrSession session) {
        if(string.IsNullOrWhiteSpace(session.Agent.AgentSessionId)) {
            return null;
        }

        try {
            var file = _transcripts.Find(session.Agent.AgentSessionId);
            if(file == null) {
                return null;
            }

            var start = Math.Max(0, ClaudeTranscript.Size(file) - TranscriptTailBytes);
            return ClaudeTranscript.ReadTurnsAfter(file, start).Turns.LastOrDefault(t => !t.Open && t.Answer.Length > 0);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            _logger.LogWarning(ex, "/ultimo: no se pudo leer el transcript de {Session}", session.Key);
            return null;
        }
    }

    private string SetScreenLines(string conversationId, string arguments) {
        if(arguments.Length == 0) {
            var current = _screenSettings.LinesFor(conversationId) ?? _options.DefaultReadLines;
            return $"En este tema /pantalla muestra {current} líneas. Cámbialo con /monitor <{TopicScreenSettings.MinLines}-{TopicScreenSettings.MaxLines}>.";
        }

        if(!int.TryParse(arguments, NumberStyles.None, CultureInfo.InvariantCulture, out var lines)
            || lines < TopicScreenSettings.MinLines || lines > TopicScreenSettings.MaxLines) {
            return $"Tiene que ser un número entre {TopicScreenSettings.MinLines} y {TopicScreenSettings.MaxLines}. Ejemplo: /monitor 80";
        }

        _screenSettings.Set(conversationId, lines);
        return $"Listo: en este tema /pantalla muestra {lines} líneas.";
    }

    private static string StatusIcon(string status) {
        return HerdrAgentStatus.Normalize(status) switch {
            HerdrAgentStatus.Working => "⏳",
            HerdrAgentStatus.Blocked => "⏸️",
            _ => "💤"
        };
    }

    [GeneratedRegex(@"^(yes|s[ií])\b", RegexOptions.IgnoreCase)]
    private static partial Regex YesPattern();

    [GeneratedRegex(@"^no\b", RegexOptions.IgnoreCase)]
    private static partial Regex NoPattern();

    private sealed record SessionTarget(HerdrSession? Session, string Rest, string? Error) {
        public static SessionTarget Fail(string error) => new(null, string.Empty, error);
    }
}
