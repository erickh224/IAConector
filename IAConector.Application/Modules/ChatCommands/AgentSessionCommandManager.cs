using System.Globalization;
using System.Text.RegularExpressions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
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
    private const int MaxSkillButtons = 20;
    private const int SkillButtonsPerRow = 2;
    private const int MaxSkillButtonChars = 32;

    private readonly IHerdrSessionManager _sessions;
    private readonly IHerdrClient _herdrClient;
    private readonly TopicScreenSettings _screenSettings;
    private readonly ClaudeTranscriptLocator _transcripts;
    private readonly IHerdrDelegationCoordinator _coordinator;
    private readonly ChatCommandButtons _buttons;
    private readonly ClaudeSkillCatalog _skills;
    private readonly ISessionTopicMap _topicMap;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly HerdrSessionsOptions _options;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly ILogger<AgentSessionCommandManager> _logger;

    public AgentSessionCommandManager(
        IHerdrSessionManager sessions,
        IHerdrClient herdrClient,
        TopicScreenSettings screenSettings,
        ClaudeTranscriptLocator transcripts,
        IHerdrDelegationCoordinator coordinator,
        ChatCommandButtons buttons,
        ClaudeSkillCatalog skills,
        ISessionTopicMap topicMap,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        IOptions<HerdrSessionsOptions> options,
        ICurrentChatUser currentChatUser,
        ILogger<AgentSessionCommandManager> logger) {
        _sessions = sessions;
        _herdrClient = herdrClient;
        _screenSettings = screenSettings;
        _transcripts = transcripts;
        _coordinator = coordinator;
        _buttons = buttons;
        _skills = skills;
        _topicMap = topicMap;
        _forumOptions = forumOptions;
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
            return ChatCommandResult.Text(Monitor(message.ConversationId, arguments));
        }

        if(command == BotCommandCatalog.Agentes) {
            return await ListAgentsAsync(cancellationToken);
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
                BotCommandCatalog.Limpiar => ConfirmClear(session, message),
                BotCommandCatalog.Resumir => ChatCommandResult.Text(await CompactAsync(session, cancellationToken)),
                BotCommandCatalog.Skills => ListSkills(session, message, target.Rest),
                BotCommandCatalog.Ultimo => ChatCommandResult.Text(await LastAnswerAsync(session, message.ConversationId, inTopic: topic != null, cancellationToken)),
                _ => ChatCommandResult.NotCommand
            };
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "/{Command}: herdr falló con la sesión {Session}", command, session.Key);
            return ChatCommandResult.Text($"⚠️ No pude hablar con herdr: {ex.Message}");
        }
    }

    /// <summary>
    /// Solo quien pidió el botón, en el mismo chat, y si sigue siendo owner. La sesión se vuelve a buscar por su
    /// terminal y se revisa de nuevo que esté libre: entre el comando y el botón pudo empezar a trabajar.
    /// </summary>
    public async Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default) {
        var denied = CheckAccess();
        if(denied != null) {
            return new ChatButtonOutcome(denied, null);
        }

        var action = _buttons.Find(callbackData);
        if(action == null) {
            return new ChatButtonOutcome("Este botón ya venció: pide el comando de nuevo.", null);
        }

        if(action.UserId != presser.Sender.Id || action.ConversationId != presser.ConversationId) {
            return new ChatButtonOutcome("Solo quien pidió el comando puede usar este botón.", null);
        }

        if(action.Kind == ChatCommandButtons.CancelClear) {
            _buttons.Forget(callbackData);
            return new ChatButtonOutcome("Cancelado.", $"Cancelado: no limpié «{action.SessionName}».");
        }

        try {
            var session = await _sessions.FindAsync(action.TerminalId, cancellationToken);
            if(session == null || !session.Writable) {
                return new ChatButtonOutcome("La sesión ya no está abierta.", $"⚠️ «{action.SessionName}» ya no está abierta.");
            }

            return action.Kind switch {
                ChatCommandButtons.Clear => await ClearAsync(session, callbackData, cancellationToken),
                ChatCommandButtons.Skill => await SendSkillAsync(session, action, presser, cancellationToken),
                _ => new ChatButtonOutcome("Botón desconocido.", null)
            };
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "Botón {Data}: herdr falló con la sesión {Session}", callbackData, action.TerminalId);
            return new ChatButtonOutcome("No pude hablar con herdr: intenta de nuevo.", null);
        }
    }

    private async Task<ChatButtonOutcome> ClearAsync(HerdrSession session, string callbackData, CancellationToken cancellationToken) {
        var busy = BusyReason(session);
        if(busy != null) {
            return new ChatButtonOutcome("No la limpié: está ocupada.", $"{busy} No la limpié; pide /limpiar de nuevo cuando termine.");
        }

        _buttons.Forget(callbackData);
        await _herdrClient.PromptAsync(session.Agent.PaneId, "/clear", cancellationToken);
        return new ChatButtonOutcome("Listo.", $"🧹 Limpié la conversación de «{session.DisplayName}».");
    }

    private async Task<ChatButtonOutcome> SendSkillAsync(HerdrSession session, ChatCommandButtonAction action, InboundChatMessage presser, CancellationToken cancellationToken) {
        var requester = new HerdrRequester(presser.Channel, action.ConversationId, presser.Sender.Id);
        var ticket = await _coordinator.DelegateDirectAsync(session.Key, "/" + action.Value, requester, cancellationToken);
        return new ChatButtonOutcome(ticket.Queued ? $"/{action.Value} en cola: va cuando se libere." : $"Mandé /{action.Value}.", null);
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

    /// <summary>
    /// Una pregunta de AskUserQuestion no es un permiso: /si y /no no eligen por la persona.
    /// Sí: la opción que dice Yes/Sí sin ampliar permisos (no «don't ask again», «auto-accept», «bypass»…) o, si no
    /// hay ninguna Yes, la primera si tampoco los amplía. Si solo quedan opciones que los amplían no responde: eso se
    /// elige a mano con /k. No: la que dice No o, si no hay, la última.
    /// </summary>
    private async Task<string> AnswerPermissionAsync(HerdrSession session, bool yes, CancellationToken cancellationToken) {
        if(!string.Equals(session.Agent.Status, HerdrAgentStatus.Blocked, StringComparison.OrdinalIgnoreCase)) {
            return $"«{session.DisplayName}» no está esperando una respuesta.";
        }

        var screen = await _herdrClient.ReadAsync(session.Agent.PaneId, PermissionScreenLines, HerdrReadSource.Visible, cancellationToken);
        if(AgentAskReader.Read(screen) != null) {
            return $"«{session.DisplayName}» te está haciendo una pregunta, no pidiendo un permiso: respóndela con sus botones o elige con /k.";
        }

        var prompt = AgentTurnReader.ReadPermissionPrompt(screen);
        if(prompt == null) {
            return $"No reconozco las opciones en la pantalla de «{session.DisplayName}». Mírala con /pantalla y responde con /k.";
        }

        var option = yes ? SafeYes(prompt.Options) : prompt.Options.FirstOrDefault(o => NoPattern().IsMatch(o.Label)) ?? prompt.Options[^1];
        if(option == null) {
            var listed = string.Join("\n", prompt.Options.Select(o => $"{o.Key}. {o.Label}"));
            return $"⚠️ No respondo /si en «{session.DisplayName}»: cada opción amplía los permisos.\n{listed}\nElige con /k <número>.";
        }

        await _herdrClient.SendKeysAsync(session.Agent.PaneId, [option.Key], cancellationToken);
        return $"▶️ Respondí «{option.Key}. {option.Label}» en «{session.DisplayName}».";
    }

    private static AgentPermissionOption? SafeYes(IReadOnlyList<AgentPermissionOption> options) {
        var yes = options.Where(o => YesPattern().IsMatch(o.Label)).ToList();
        var candidates = yes.Count > 0 ? yes : [options[0]];
        return candidates.FirstOrDefault(o => !WidensPermissions().IsMatch(o.Label));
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

    private ChatCommandResult ConfirmClear(HerdrSession session, InboundChatMessage message) {
        var busy = BusyReason(session);
        if(busy != null) {
            return ChatCommandResult.Text($"{busy} No la limpio a mitad de una tarea: espera a que termine o usa /parar.");
        }

        var yes = _buttons.Register(ButtonAction(ChatCommandButtons.Clear, session, message));
        var no = _buttons.Register(ButtonAction(ChatCommandButtons.CancelClear, session, message));
        return ChatCommandResult.WithButtons(
            $"🧹 ¿Limpio la conversación de «{session.DisplayName}»? El agente pierde el contexto actual (/clear).",
            [[new ChatButton("Sí, limpiar", yes), new ChatButton("Cancelar", no)]]);
    }

    private async Task<string> CompactAsync(HerdrSession session, CancellationToken cancellationToken) {
        var busy = BusyReason(session);
        if(busy != null) {
            return $"{busy} Pídelo cuando termine.";
        }

        await _herdrClient.PromptAsync(session.Agent.PaneId, "/compact", cancellationToken);
        return $"🗜️ Mandé /compact a «{session.DisplayName}»: resume su contexto en unos segundos.";
    }

    /// <summary>Por qué no conviene mandarle un comando de sesión ahora: trabaja, espera un permiso o tiene una tarea del bot en curso.</summary>
    private string? BusyReason(HerdrSession session) {
        var status = HerdrAgentStatus.Normalize(session.Agent.Status);
        if(status == HerdrAgentStatus.Working) {
            return $"⏳ «{session.DisplayName}» está trabajando.";
        }

        if(status == HerdrAgentStatus.Blocked) {
            return $"⏸️ «{session.DisplayName}» está esperando un permiso (/si, /no).";
        }

        var terminal = session.Agent.TerminalId;
        var pending = _coordinator.ListActive().Any(d => terminal is { Length: > 0 } ? d.TerminalId == terminal : d.PaneId == session.Agent.PaneId);
        return pending ? $"⏳ «{session.DisplayName}» tiene una tarea en curso." : null;
    }

    /// <summary>
    /// Las sesiones, primero las que esperan un permiso, después las que trabajan, las que terminaron y las quietas.
    /// Las que tienen tema llevan un botón que lo abre; las demás salen solo en el texto.
    /// </summary>
    private async Task<ChatCommandResult> ListAgentsAsync(CancellationToken cancellationToken) {
        IReadOnlyList<HerdrSession> sessions;
        try {
            sessions = await _sessions.ListAsync(cancellationToken);
        } catch(InvalidOperationException ex) {
            return ChatCommandResult.Text($"⚠️ No pude consultar herdr: {ex.Message}");
        }

        if(sessions.Count == 0) {
            return ChatCommandResult.Text("No hay sesiones de Claude Code abiertas en herdr. Abre una con /nuevo <carpeta>.");
        }

        var forum = _forumOptions.CurrentValue;
        var topics = forum.IsForumEnabled
            ? await _topicMap.ListAsync(ChatChannel.Telegram.ToString(), forum.ForumChatId, cancellationToken)
            : [];
        var ordered = sessions.OrderBy(s => StatusOrder(s.Agent.Status)).ThenBy(s => s.Number).ToList();
        var lines = new List<string>();
        var rows = new List<IReadOnlyList<ChatButton>>();
        foreach(var session in ordered) {
            var label = $"{TopicIcon(forum, session.Agent.Status)} #{session.Number} {session.DisplayName}";
            var topic = TopicOf(topics, session);
            if(topic != null) {
                rows.Add([ChatButton.Link(Shorten(label, 60), ForumTopicUrl.For(forum.ForumChatId, topic.ThreadId))]);
            }

            var notes = (session.Writable ? string.Empty : " · solo lectura") + (topic == null && forum.IsForumEnabled ? " · sin tema" : string.Empty);
            lines.Add(label + notes);
        }

        var text = $"🤖 Sesiones ({ordered.Count}):\n" + string.Join("\n", lines);
        return rows.Count > 0 ? ChatCommandResult.WithButtons(text, rows) : ChatCommandResult.Text(text);
    }

    private static SessionTopicLink? TopicOf(IReadOnlyList<SessionTopicLink> topics, HerdrSession session) {
        var terminal = session.Agent.TerminalId;
        return topics.FirstOrDefault(t => t.State == SessionTopicState.Open
            && (terminal is { Length: > 0 } && t.TerminalId.Length > 0 ? t.TerminalId == terminal : t.PaneId == session.Agent.PaneId));
    }

    private static int StatusOrder(string status) {
        return HerdrAgentStatus.Normalize(status) switch {
            HerdrAgentStatus.Blocked => 0,
            HerdrAgentStatus.Working => 1,
            HerdrAgentStatus.Done => 2,
            _ => 3
        };
    }

    private static string TopicIcon(TelegramForumOptions forum, string status) {
        var icons = forum.TopicStatusIcons;
        return HerdrAgentStatus.Normalize(status) switch {
            HerdrAgentStatus.Blocked => icons.Blocked,
            HerdrAgentStatus.Working => icons.Working,
            HerdrAgentStatus.Done => icons.Done,
            _ => icons.Idle
        };
    }

    private ChatCommandResult ListSkills(HerdrSession session, InboundChatMessage message, string filter) {
        var projectDir = session.Agent.Cwd is { Length: > 0 } cwd && _sessions.IsAllowedDirectory(cwd) ? cwd : null;
        var skills = ClaudeSkillCatalog.Filter(_skills.List(projectDir), filter);
        if(skills.Count == 0) {
            return ChatCommandResult.Text(filter.Length > 0
                ? $"No hay skills que digan «{filter}». Prueba /skills sin filtro."
                : "No encontré skills en ~/.claude ni en la carpeta del proyecto. Igual puedes escribir cualquier /comando en el tema.");
        }

        var shown = skills.Take(MaxSkillButtons).ToList();
        var rows = shown
            .Select(skill => new ChatButton(ButtonLabel(skill.Name), _buttons.Register(ButtonAction(ChatCommandButtons.Skill, session, message, skill.Name))))
            .Chunk(SkillButtonsPerRow)
            .Select(row => (IReadOnlyList<ChatButton>)row)
            .ToList();
        var more = skills.Count > shown.Count ? $" Muestro {shown.Count}; filtra con /skills <texto>." : string.Empty;
        var list = string.Join("\n", shown.Select(s => s.Description.Length > 0 ? $"/{s.Name} — {Shorten(s.Description, 60)}" : $"/{s.Name}"));
        return ChatCommandResult.WithButtons($"🧩 Skills para «{session.DisplayName}» ({skills.Count}). Toca una para mandarla.{more}\n\n{list}", rows);
    }

    private static ChatCommandButtonAction ButtonAction(string kind, HerdrSession session, InboundChatMessage message, string? value = null) {
        return new ChatCommandButtonAction(kind, message.ConversationId, message.Sender.Id, session.Key, session.DisplayName, value);
    }

    private static string ButtonLabel(string skillName) {
        return Shorten("/" + skillName, MaxSkillButtonChars);
    }

    private static string Shorten(string text, int max) {
        var line = text.ReplaceLineEndings(" ").Trim();
        return line.Length <= max ? line : line[..(max - 1)].TrimEnd() + "…";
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

    private string Monitor(string conversationId, string arguments) {
        var words = arguments.ToLowerInvariant().Split((char[])[' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if(words.Length == 0) {
            return MonitorStatus(conversationId);
        }

        if(words[0] == "avance") {
            return words.Length == 2 && OnOff(words[1]) is { } on ? SetProgress(conversationId, on) : "Usa /monitor avance on o /monitor avance off.";
        }

        if(words.Length == 1 && OnOff(words[0]) is { } shortcut) {
            return SetProgress(conversationId, shortcut);
        }

        if(words.Length != 1 || !int.TryParse(words[0], NumberStyles.None, CultureInfo.InvariantCulture, out var lines)
            || lines < TopicScreenSettings.MinLines || lines > TopicScreenSettings.MaxLines) {
            return $"Las líneas tienen que ser un número entre {TopicScreenSettings.MinLines} y {TopicScreenSettings.MaxLines}. Ejemplo: /monitor 80. El avance se prende y apaga con /monitor avance on|off.";
        }

        _screenSettings.Set(conversationId, lines);
        return $"Listo: en este tema /pantalla y /leer muestran {lines} líneas.";
    }

    private static bool? OnOff(string word) {
        return word switch {
            "on" or "si" or "sí" => true,
            "off" or "no" => false,
            _ => null
        };
    }

    private string SetProgress(string conversationId, bool on) {
        _screenSettings.SetProgress(conversationId, on);
        if(!on) {
            return "Listo: en este tema ya no edito el mensaje de avance mientras la sesión trabaja. Lo vuelves a prender con /monitor avance on.";
        }

        return _options.ProgressAfterSeconds > 0
            ? $"Listo: si la sesión trabaja más de {ClaudeTranscript.Elapsed(TimeSpan.FromSeconds(_options.ProgressAfterSeconds))}, dejo un mensaje de avance que edito cada minuto."
            : "Lo dejé prendido en este tema, pero el avance está apagado en la configuración (Herdr:ProgressAfterSeconds en 0).";
    }

    private string MonitorStatus(string conversationId) {
        var lines = _screenSettings.LinesFor(conversationId) ?? _options.DefaultReadLines;
        var progress = !_screenSettings.ProgressOn(conversationId)
            ? "apagado"
            : _options.ProgressAfterSeconds > 0
                ? $"prendido (tras {ClaudeTranscript.Elapsed(TimeSpan.FromSeconds(_options.ProgressAfterSeconds))} trabajando, un mensaje con tiempo, pasos y último paso que se edita cada minuto)"
                : "apagado en la configuración (Herdr:ProgressAfterSeconds en 0)";
        return $"📡 En este tema:\n• /pantalla y /leer muestran {lines} líneas. Cámbialo con /monitor <{TopicScreenSettings.MinLines}-{TopicScreenSettings.MaxLines}>.\n"
            + $"• Avance mientras la sesión trabaja: {progress}. Cámbialo con /monitor avance on|off.";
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

    [GeneratedRegex(@"don'?t ask|auto-?accept|bypass|always|allow all|during this session|for this session|no (vuelvas a )?preguntar|siempre|acepta(r)? todo", RegexOptions.IgnoreCase)]
    private static partial Regex WidensPermissions();

    [GeneratedRegex(@"^no\b", RegexOptions.IgnoreCase)]
    private static partial Regex NoPattern();

    private sealed record SessionTarget(HerdrSession? Session, string Rest, string? Error) {
        public static SessionTarget Fail(string error) => new(null, string.Empty, error);
    }
}
