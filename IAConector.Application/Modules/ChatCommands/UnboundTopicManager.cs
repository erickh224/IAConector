using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Persistence;
using IAConector.Abstractions.Sandbox;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Modules.Workspaces;
using IAConector.Application.Options;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatCommands;

internal interface IUnboundTopicManager {
    Task<ChatCommandResult?> TryHandleAsync(InboundChatMessage message, CancellationToken cancellationToken = default);

    Task<ChatCommandResult?> TryCreateHereAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default);

    bool Handles(string callbackData);

    Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default);
}

internal sealed class UnboundTopicManager : IUnboundTopicManager {

    public const string OpenHere = "topic-open";
    public const string PickFolder = "topic-folder";
    public const string LinkSession = "topic-link";
    public const int MaxFolderButtons = 8;
    public const int MaxLinkButtons = 6;

    private const int _maxButtonChars = 40;

    private static readonly string _channel = ChatChannel.Telegram.ToString();

    private readonly ISessionTopicMap _topicMap;
    private readonly IHerdrSessionManager _sessions;
    private readonly IHerdrTopicSynchronizer _topics;
    private readonly IAgentSessionCreationManager _creator;
    private readonly IWorkspaceCatalogManager _workspaces;
    private readonly ChatCommandButtons _buttons;
    private readonly UnboundTopicMemory _memory;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UnboundTopicManager> _logger;

    public UnboundTopicManager(
        ISessionTopicMap topicMap,
        IHerdrSessionManager sessions,
        IHerdrTopicSynchronizer topics,
        IAgentSessionCreationManager creator,
        IWorkspaceCatalogManager workspaces,
        ChatCommandButtons buttons,
        UnboundTopicMemory memory,
        IOptionsMonitor<HerdrSessionsOptions> options,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        ICurrentChatUser currentChatUser,
        TimeProvider timeProvider,
        ILogger<UnboundTopicManager> logger) {
        _topicMap = topicMap;
        _sessions = sessions;
        _topics = topics;
        _creator = creator;
        _workspaces = workspaces;
        _buttons = buttons;
        _memory = memory;
        _options = options;
        _forumOptions = forumOptions;
        _currentChatUser = currentChatUser;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<ChatCommandResult?> TryHandleAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        ForumTopicTarget? topic;
        try {
            topic = await FindUnboundTopicAsync(message, cancellationToken);
        } catch(Exception ex) when(ex is not OperationCanceledException) {
            _logger.LogWarning(ex, "No pude revisar si el tema {Conversation} tiene sesión; no le paso el mensaje al asistente.", message.ConversationId);
            return ChatCommandResult.Text("⚠️ No pude revisar qué sesión tiene este tema. Intenta de nuevo en un momento.");
        }

        if(topic == null) {
            return null;
        }

        var now = _timeProvider.GetUtcNow();
        if(CanCreate() && !string.IsNullOrWhiteSpace(message.Text) && !message.Text.TrimStart().StartsWith('/')
            && _memory.IsAwaitingFolder(message.ConversationId, message.Sender.Id, now)) {
            return await CreateHereAsync(message.Text.Trim(), message.ConversationId, topic, cancellationToken);
        }

        if(!_memory.ShouldHint(message.ConversationId, _currentChatUser.IsAtLeast(ChatRoles.Owner), now)) {
            return ChatCommandResult.AlreadyAnswered;
        }

        _logger.LogInformation("Mensaje en el tema {Conversation}, que no tiene sesión de herdr: aviso una vez y no lo paso al asistente.", message.ConversationId);
        return await BuildHintAsync(message, cancellationToken);
    }

    public async Task<ChatCommandResult?> TryCreateHereAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default) {
        var topic = await FindUnboundTopicAsync(message, cancellationToken);
        return topic == null ? null : await CreateHereAsync(arguments, message.ConversationId, topic, cancellationToken);
    }

    public bool Handles(string callbackData) {
        return _buttons.Find(callbackData)?.Kind is OpenHere or PickFolder or LinkSession;
    }

    public async Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default) {
        var action = _buttons.Find(callbackData);
        if(action == null) {
            return new ChatButtonOutcome("Este botón ya venció: escribe de nuevo en el tema.", null);
        }

        if(action.UserId != presser.Sender.Id || action.ConversationId != presser.ConversationId) {
            return new ChatButtonOutcome("Solo quien escribió en el tema puede usar este botón.", null);
        }

        if(!_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return new ChatButtonOutcome("Solo el owner puede manejar las sesiones de herdr.", null);
        }

        if(!_options.CurrentValue.Enabled) {
            return new ChatButtonOutcome("La integración con herdr está apagada.", "La integración con herdr está apagada (Herdr:Enabled).");
        }

        var topic = await FindUnboundTopicAsync(action.ConversationId, cancellationToken);
        if(topic == null) {
            _buttons.Forget(callbackData);
            return new ChatButtonOutcome("Este tema ya tiene sesión.", "✅ Este tema ya tiene una sesión: escribe aquí y le llega.");
        }

        try {
            return action.Kind switch {
                OpenHere => await ShowFoldersAsync(action, cancellationToken),
                PickFolder => await PickFolderAsync(action, callbackData, topic, cancellationToken),
                LinkSession => await LinkAsync(action, callbackData, topic, cancellationToken),
                _ => new ChatButtonOutcome("Botón desconocido.", null)
            };
        } catch(InvalidOperationException ex) {
            _logger.LogWarning(ex, "Botón {Data}: herdr falló en el tema {Conversation}.", callbackData, action.ConversationId);
            return new ChatButtonOutcome("No pude hablar con herdr: intenta de nuevo.", null);
        }
    }

    private Task<ForumTopicTarget?> FindUnboundTopicAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        if(message.Channel != ChatChannel.Telegram || message.ThreadId == null) {
            return Task.FromResult<ForumTopicTarget?>(null);
        }

        _memory.RememberName(message.ConversationId, message.TopicName);
        return FindUnboundTopicAsync(message.ConversationId, cancellationToken);
    }

    private async Task<ForumTopicTarget?> FindUnboundTopicAsync(string conversationId, CancellationToken cancellationToken) {
        var address = ChatAddress.Parse(conversationId);
        if(address.ThreadId is not { } threadId || !_forumOptions.CurrentValue.IsForumChat(address.ChatId)) {
            return null;
        }

        var link = await _topicMap.FindByThreadAsync(_channel, address.ChatId, threadId, cancellationToken);
        return link == null ? new ForumTopicTarget(threadId, _memory.NameOf(conversationId)) : null;
    }

    private bool CanCreate() {
        var options = _options.CurrentValue;
        return options.Enabled && options.AllowCreateSessions && _currentChatUser.IsAtLeast(ChatRoles.Owner);
    }

    private async Task<ChatCommandResult> BuildHintAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        const string noSession = "ℹ️ Este tema no tiene una sesión de herdr, así que no hago nada con lo que escribas aquí.";
        if(!_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return ChatCommandResult.Text(noSession);
        }

        var options = _options.CurrentValue;
        if(!options.Enabled) {
            return ChatCommandResult.Text($"{noSession} La integración con herdr está apagada (Herdr:Enabled). Para hablar con el asistente, escribe en el tema General.");
        }

        var rows = new List<IReadOnlyList<ChatButton>>();
        string text;
        if(options.AllowCreateSessions) {
            rows.Add([new ChatButton("Abrir sesión aquí", Register(OpenHere, message))]);
            text = $"{noSession} Toca «Abrir sesión aquí» para abrir Claude Code en una carpeta y dejarlo en este tema, o escribe /nuevo <carpeta>.";
        } else {
            text = $"{noSession} Abrir sesiones desde el chat está apagado: para activarlo, pon \"AllowCreateSessions\": true en la sección Herdr de la configuración.";
        }

        var unbound = await ListUnboundSessionsAsync(cancellationToken);
        if(unbound.Count > 0) {
            text += " También puedes vincular aquí una pestaña de herdr que no tiene tema.";
            rows.AddRange(unbound.Take(MaxLinkButtons).Select(session => (IReadOnlyList<ChatButton>)[
                new ChatButton(Shorten($"Vincular «{session.DisplayName}»"), Register(LinkSession, message, session.Key, session.DisplayName))
            ]));
        }

        return rows.Count == 0 ? ChatCommandResult.Text(text) : ChatCommandResult.WithButtons(text, rows);
    }

    private async Task<IReadOnlyList<HerdrSession>> ListUnboundSessionsAsync(CancellationToken cancellationToken) {
        var forum = _forumOptions.CurrentValue;
        try {
            var sessions = await _sessions.ListAsync(cancellationToken);
            if(sessions.Count == 0) {
                return [];
            }

            var links = await _topicMap.ListAsync(_channel, forum.ForumChatId.Trim(), cancellationToken);
            var matches = SessionTopicMatcher.Match(sessions, links, session => HerdrTopicNamer.Name(session, forum.WorkspaceNames));
            return sessions
                .Where(session => !matches.TryGetValue(session, out var link) || link.State is SessionTopicState.DeletedByUser or SessionTopicState.Silenced)
                .ToList();
        } catch(InvalidOperationException ex) {
            _logger.LogDebug(ex, "No pude listar las pestañas de herdr para ofrecer vincularlas.");
            return [];
        }
    }

    private async Task<ChatButtonOutcome> ShowFoldersAsync(ChatCommandButtonAction action, CancellationToken cancellationToken) {
        if(!_options.CurrentValue.AllowCreateSessions) {
            return new ChatButtonOutcome("Abrir sesiones está apagado.", "Abrir sesiones desde el chat está apagado: para activarlo, pon \"AllowCreateSessions\": true en la sección Herdr de la configuración.");
        }

        var root = RootFolder();
        if(root == null) {
            return new ChatButtonOutcome("Falta la carpeta raíz.", "Falta Herdr:AllowedRootPath: sin raíz permitida no abro sesiones.");
        }

        _memory.AwaitFolder(action.ConversationId, action.UserId, _timeProvider.GetUtcNow());
        var folders = await KnownFoldersAsync(root, cancellationToken);
        var buttons = folders
            .Select(folder => new ChatButton(Shorten("📁 " + FolderLabel(folder, root)), Register(PickFolder, action, folder)))
            .ToList();
        var text = buttons.Count == 0
            ? $"📁 ¿En qué carpeta abro Claude Code para este tema? Escríbela aquí, relativa a {root} o completa. Si quieres, agrega un nombre después de la carpeta."
            : $"📁 ¿En qué carpeta abro Claude Code para este tema? Toca una, o escribe aquí otra, relativa a {root} o completa. Si quieres, agrega un nombre después de la carpeta.";
        return new ChatButtonOutcome("Elige la carpeta.", text, buttons);
    }

    private async Task<ChatButtonOutcome> PickFolderAsync(ChatCommandButtonAction action, string callbackData, ForumTopicTarget topic, CancellationToken cancellationToken) {
        var folder = action.Value ?? string.Empty;
        var arguments = folder.Contains(' ') ? $"\"{folder}\"" : folder;
        var result = await CreateHereAsync(arguments, action.ConversationId, topic, cancellationToken);
        var bound = await FindUnboundTopicAsync(action.ConversationId, cancellationToken) == null;
        if(bound) {
            _buttons.Forget(callbackData);
            _memory.StopAwaitingFolder(action.ConversationId, action.UserId);
        }

        return new ChatButtonOutcome(bound ? "Sesión abierta." : "No quedó en este tema.", result.Reply);
    }

    private async Task<ChatButtonOutcome> LinkAsync(ChatCommandButtonAction action, string callbackData, ForumTopicTarget topic, CancellationToken cancellationToken) {
        var session = await _sessions.FindAsync(action.TerminalId, cancellationToken);
        if(session == null) {
            return new ChatButtonOutcome("Esa pestaña ya no está.", $"⚠️ «{action.SessionName}» ya no está abierta en herdr.");
        }

        var linked = await _topics.BindExistingAsync(session, topic.ThreadId, topic.Name ?? session.DisplayName, cancellationToken);
        if(!linked) {
            return new ChatButtonOutcome("No la vinculé.", $"⚠️ No vinculé «{session.DisplayName}»: ya tiene un tema, o este tema ya tiene sesión.");
        }

        _buttons.Forget(callbackData);
        return new ChatButtonOutcome("Vinculada.", $"🔗 Vinculé «{session.DisplayName}» a este tema: lo que escribas aquí le llega a esa sesión.");
    }

    private async Task<ChatCommandResult> CreateHereAsync(string arguments, string conversationId, ForumTopicTarget topic, CancellationToken cancellationToken) {
        if(!_memory.TryBeginCreate(conversationId)) {
            return ChatCommandResult.Text("⏳ Ya estoy abriendo la sesión de este tema: espera un momento.");
        }

        try {
            return await _creator.CreateInTopicAsync(arguments, topic, cancellationToken);
        } finally {
            _memory.EndCreate(conversationId);
        }
    }

    private async Task<IReadOnlyList<string>> KnownFoldersAsync(string root, CancellationToken cancellationToken) {
        var candidates = new List<string>();
        try {
            candidates.AddRange((await _sessions.ListAsync(cancellationToken)).Select(session => session.Agent.Cwd));
        } catch(InvalidOperationException ex) {
            _logger.LogDebug(ex, "No pude listar las sesiones de herdr para sugerir carpetas.");
        }

        candidates.AddRange(_workspaces.ListRepositories().Select(repository => repository.Path));
        candidates.AddRange(RecentSubfolders(root));
        return candidates
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)))
            .Where(path => PathComparison.IsSameOrUnder(path, root) && Directory.Exists(path))
            .Distinct(PathComparison.Comparer)
            .Take(MaxFolderButtons)
            .ToList();
    }

    private static IEnumerable<string> RecentSubfolders(string root) {
        try {
            return new DirectoryInfo(root).EnumerateDirectories()
                .Where(directory => !directory.Name.StartsWith('.') && !directory.Attributes.HasFlag(FileAttributes.Hidden))
                .OrderByDescending(directory => directory.LastWriteTimeUtc)
                .Take(MaxFolderButtons)
                .Select(directory => directory.FullName)
                .ToList();
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    private string? RootFolder() {
        var configured = _options.CurrentValue.AllowedRootPath;
        if(string.IsNullOrWhiteSpace(configured)) {
            return null;
        }

        try {
            return AgentSessionCreationManager.RealPath(configured);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
            return null;
        }
    }

    private static string FolderLabel(string folder, string root) {
        var relative = Path.GetRelativePath(root, folder);
        return relative == "." ? $"{Path.GetFileName(root)} (raíz)" : relative;
    }

    private static string Shorten(string text) {
        return text.Length <= _maxButtonChars ? text : text[..(_maxButtonChars - 1)].TrimEnd() + "…";
    }

    private string Register(string kind, InboundChatMessage message, string terminalId = "", string sessionName = "") {
        return _buttons.Register(new ChatCommandButtonAction(kind, message.ConversationId, message.Sender.Id, terminalId, sessionName));
    }

    private string Register(string kind, ChatCommandButtonAction from, string value) {
        return _buttons.Register(new ChatCommandButtonAction(kind, from.ConversationId, from.UserId, string.Empty, string.Empty, value));
    }
}
