using System.Security.Cryptography;
using System.Text.RegularExpressions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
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

internal interface IAgentSessionCreationManager {
    Task<ChatCommandResult> CreateAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default);

    Task<ChatCommandResult> CreateInTopicAsync(string arguments, ForumTopicTarget topic, CancellationToken cancellationToken = default);
}

internal sealed record ForumTopicTarget(long ThreadId, string? Name);

internal sealed partial class AgentSessionCreationManager : IAgentSessionCreationManager {

    private const int _maxLabelChars = 30;
    private const int _sessionWaitAttempts = 20;

    private readonly IHerdrClient _herdrClient;
    private readonly ClaudeSessionLauncher _launcher;
    private readonly IHerdrSessionManager _sessions;
    private readonly HerdrCreatedSessionRegistry _createdSessions;
    private readonly IHerdrTopicSynchronizer _topics;
    private readonly IWorkspaceCatalogManager _workspaces;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly IOptionsMonitor<TelegramForumOptions> _forumOptions;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AgentSessionCreationManager> _logger;

    public AgentSessionCreationManager(
        IHerdrClient herdrClient,
        ClaudeSessionLauncher launcher,
        IHerdrSessionManager sessions,
        HerdrCreatedSessionRegistry createdSessions,
        IHerdrTopicSynchronizer topics,
        IWorkspaceCatalogManager workspaces,
        IOptionsMonitor<HerdrSessionsOptions> options,
        IOptionsMonitor<TelegramForumOptions> forumOptions,
        ICurrentChatUser currentChatUser,
        TimeProvider timeProvider,
        ILogger<AgentSessionCreationManager> logger) {
        _herdrClient = herdrClient;
        _launcher = launcher;
        _sessions = sessions;
        _createdSessions = createdSessions;
        _topics = topics;
        _workspaces = workspaces;
        _options = options;
        _forumOptions = forumOptions;
        _currentChatUser = currentChatUser;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    internal TimeSpan SessionWaitInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    public Task<ChatCommandResult> CreateAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default) {
        return CreateCoreAsync(arguments, null, cancellationToken);
    }

    public Task<ChatCommandResult> CreateInTopicAsync(string arguments, ForumTopicTarget topic, CancellationToken cancellationToken = default) {
        return CreateCoreAsync(arguments, topic, cancellationToken);
    }

    private async Task<ChatCommandResult> CreateCoreAsync(string arguments, ForumTopicTarget? topic, CancellationToken cancellationToken) {
        var options = _options.CurrentValue;
        if(!_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return ChatCommandResult.Text("Solo el owner puede abrir sesiones de Claude Code.");
        }

        if(!options.Enabled) {
            return ChatCommandResult.Text("La integración con herdr está apagada (Herdr:Enabled).");
        }

        if(!options.AllowCreateSessions) {
            return ChatCommandResult.Text("Abrir sesiones desde el chat está apagado. Para activarlo, pon \"AllowCreateSessions\": true en la sección Herdr de la configuración.");
        }

        var (folder, name) = SplitArguments(arguments);
        if(folder.Length == 0) {
            return ChatCommandResult.Text("Uso: /nuevo <carpeta o repo> [nombre]. La carpeta va relativa a la raíz permitida o completa.");
        }

        var directory = ResolveDirectory(folder, options.AllowedRootPath, out var problem);
        if(directory == null) {
            return ChatCommandResult.Text(problem!);
        }

        var label = SafeLabel(name.Length > 0 ? name : topic?.Name ?? string.Empty);
        if(label.Length == 0 && name.Length == 0) {
            label = SafeLabel(DefaultName(folder, directory));
        }

        if(label.Length == 0) {
            return ChatCommandResult.Text("El nombre de la sesión necesita letras o números.");
        }

        string paneId;
        try {
            var workspace = await HerdrWorkspaceChooser.ChooseAsync(_herdrClient, options.CreateSessionsWorkspaceId, cancellationToken);
            paneId = await _herdrClient.CreateTabAsync(workspace, directory, label, cancellationToken);
        } catch(InvalidOperationException ex) {
            return ChatCommandResult.Text($"⚠️ No pude crear la pestaña en herdr: {ex.Message}");
        }

        _createdSessions.Add(paneId);
        var reserved = topic != null && await ReserveTopicAsync(paneId, topic, label, cancellationToken);
        var startError = await _launcher.StartAsync(paneId, $"{Slug(label)}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant()}", cancellationToken);
        if(startError != null) {
            if(reserved) {
                await ReleaseTopicAsync(topic!.ThreadId, cancellationToken);
            }

            return ChatCommandResult.Text($"⚠️ Creé la pestaña «{label}», pero Claude Code no arrancó: {startError}. Revísala en herdr.");
        }

        return await ReplyWithTopicAsync(paneId, label, directory, reserved ? topic!.ThreadId : null, cancellationToken);
    }

    private async Task<bool> ReserveTopicAsync(string paneId, ForumTopicTarget topic, string label, CancellationToken cancellationToken) {
        try {
            return await _topics.ReserveForNewTabAsync(paneId, topic.ThreadId, topic.Name ?? label, cancellationToken);
        } catch(Exception ex) when(ex is InvalidOperationException or HttpRequestException) {
            _logger.LogWarning(ex, "No pude reservar el tema {ThreadId} para {PaneId}; la sesión tendrá un tema propio.", topic.ThreadId, paneId);
            return false;
        }
    }

    internal string? ResolveDirectory(string folder, string allowedRoot, out string? problem) {
        problem = null;
        if(string.IsNullOrWhiteSpace(allowedRoot)) {
            problem = "Falta Herdr:AllowedRootPath: sin raíz permitida no abro sesiones.";
            return null;
        }

        string realRoot;
        string candidate;
        try {
            realRoot = RealPath(allowedRoot);
            var catalogPath = folder.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]) < 0 ? _workspaces.ResolvePath(folder) : null;
            candidate = catalogPath ?? (Path.IsPathRooted(folder) ? folder : Path.Combine(allowedRoot, folder));
            candidate = RealPath(candidate);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
            problem = $"No pude leer la carpeta «{folder}»: {ex.Message}";
            return null;
        }

        if(!IsUnder(candidate, realRoot)) {
            problem = $"La carpeta «{candidate}» está fuera de la permitida ({realRoot}).";
            return null;
        }

        if(!Directory.Exists(candidate)) {
            problem = $"La carpeta «{candidate}» no existe.";
            return null;
        }

        return candidate;
    }

    internal static string RealPath(string path) {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full) ?? string.Empty;
        var current = root;
        foreach(var part in full[root.Length..].Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries)) {
            current = Path.Combine(current, part);
            var info = new DirectoryInfo(current);
            if(info.Exists && info.LinkTarget != null) {
                current = info.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? current;
            }
        }

        return Path.TrimEndingDirectorySeparator(current);
    }

    private static bool IsUnder(string path, string root) {
        return PathComparison.IsSameOrUnder(path, root);
    }

    private async Task ReleaseTopicAsync(long threadId, CancellationToken cancellationToken) {
        try {
            await _topics.ReleaseReservationAsync(threadId, cancellationToken);
        } catch(Exception ex) when(ex is InvalidOperationException or HttpRequestException) {
            _logger.LogWarning(ex, "No pude liberar el tema {ThreadId} reservado para una pestaña donde Claude Code no arrancó.", threadId);
        }
    }

    private async Task<ChatCommandResult> ReplyWithTopicAsync(string paneId, string label, string directory, long? boundThreadId, CancellationToken cancellationToken) {
        var (session, sessions) = await WaitForSessionAsync(paneId, cancellationToken);
        if(session == null) {
            return ChatCommandResult.Text(boundThreadId == null
                ? $"✅ Abrí «{label}» en {directory}. Todavía no aparece en herdr: búscala en un momento con /agentes."
                : $"✅ Abrí «{label}» en {directory}. Todavía no aparece en herdr: cuando aparezca, este tema queda como el suyo.");
        }

        var forum = _forumOptions.CurrentValue;
        if(forum.IsForumEnabled) {
            try {
                var topic = (await _topics.SyncAsync(sessions, cancellationToken)).FirstOrDefault(t => t.Session.Agent.PaneId == paneId);
                if(topic != null && topic.Topic.ThreadId == boundThreadId) {
                    return ChatCommandResult.Text($"✅ Abrí «{label}» (#{session.Number}) en {directory}. Este tema ya es el de esa sesión: lo que escribas aquí le llega a Claude Code.");
                }

                if(topic != null) {
                    var url = ForumTopicUrl.For(forum.ForumChatId, topic.Topic.ThreadId);
                    return ChatCommandResult.WithButtons(
                        $"✅ Abrí «{label}» (#{session.Number}) en {directory}. Escríbele en su tema: {url}",
                        [[ChatButton.Link($"Abrir el tema de «{label}»", url)]]);
                }
            } catch(Exception ex) when(ex is InvalidOperationException or HttpRequestException) {
                _logger.LogWarning(ex, "/nuevo: no pude crear el tema de {PaneId}.", paneId);
            }
        }

        return ChatCommandResult.Text($"✅ Abrí «{label}» (#{session.Number}) en {directory}. Mira su pantalla con /pantalla {session.Number}.");
    }

    private async Task<(HerdrSession? Session, IReadOnlyList<HerdrSession> All)> WaitForSessionAsync(string paneId, CancellationToken cancellationToken) {
        for(var attempt = 0; attempt < _sessionWaitAttempts; attempt++) {
            try {
                var sessions = await _sessions.ListAsync(cancellationToken);
                var session = sessions.FirstOrDefault(s => s.Agent.PaneId == paneId);
                if(session != null) {
                    return (session, sessions);
                }
            } catch(InvalidOperationException ex) {
                _logger.LogDebug(ex, "/nuevo: herdr no listó las sesiones todavía.");
            }

            await Task.Delay(SessionWaitInterval, _timeProvider, cancellationToken);
        }

        return (null, []);
    }

    private static (string Folder, string Name) SplitArguments(string arguments) {
        var text = arguments.Trim();
        if(text.StartsWith('"')) {
            var close = text.IndexOf('"', 1);
            return close < 0 ? (text.Trim('"').Trim(), string.Empty) : (text[1..close].Trim(), text[(close + 1)..].Trim());
        }

        var parts = text.Split((char[])[' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 0 ? (string.Empty, string.Empty) : (parts[0], parts.Length > 1 ? parts[1].Trim() : string.Empty);
    }

    private static string DefaultName(string folder, string directory) {
        var typed = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return typed is { Length: > 0 } and not "." and not ".." ? typed : Path.GetFileName(directory);
    }

    private static string SafeLabel(string name) {
        var label = LabelPattern().Replace(name, string.Empty).Trim();
        return label.Length > _maxLabelChars ? label[.._maxLabelChars].TrimEnd() : label;
    }

    private static string Slug(string label) {
        var slug = new string(label.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return slug.Length == 0 ? "sesion" : slug;
    }

    [GeneratedRegex(@"[^\p{L}\p{Nd} _-]")]
    private static partial Regex LabelPattern();
}
