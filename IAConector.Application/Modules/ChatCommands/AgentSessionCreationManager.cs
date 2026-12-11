using System.Security.Cryptography;
using System.Text.RegularExpressions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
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
    /// <param name="arguments">«&lt;carpeta o repo&gt; [nombre]»; la carpeta puede ir entre comillas si tiene espacios.</param>
    Task<ChatCommandResult> CreateAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// /nuevo &lt;carpeta&gt;: abre una pestaña de herdr con Claude Code en una carpeta dentro de Herdr:AllowedRootPath y le
/// crea su tema. La carpeta se compara ya resuelta (sin «..» ni enlaces simbólicos), así que un enlace dentro de la
/// raíz que apunte afuera se rechaza. Solo por eso se acepta sin preguntar el aviso de Claude «¿confías en esta
/// carpeta?»: nunca se acepta para una carpeta fuera de la raíz.
/// </summary>
internal sealed partial class AgentSessionCreationManager : IAgentSessionCreationManager {

    private const int TrustScreenLines = 40;
    private const int MaxLabelChars = 30;
    private const int SessionWaitAttempts = 20;

    private static readonly TimeSpan TrustWait = TimeSpan.FromSeconds(75);
    private static readonly TimeSpan CursorSettle = TimeSpan.FromMilliseconds(400);

    private readonly IHerdrClient _herdrClient;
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

    /// <summary>Cada cuánto se mira la pantalla buscando el aviso de confianza mientras Claude arranca.</summary>
    internal TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Cada cuánto se busca la sesión nueva en herdr después de arrancarla.</summary>
    internal TimeSpan SessionWaitInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    public async Task<ChatCommandResult> CreateAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default) {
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

        var label = SafeLabel(name.Length > 0 ? name : DefaultName(folder, directory));
        if(label.Length == 0) {
            return ChatCommandResult.Text("El nombre de la sesión necesita letras o números.");
        }

        string paneId;
        try {
            var workspace = await ChooseWorkspaceAsync(options, cancellationToken);
            paneId = await _herdrClient.CreateTabAsync(workspace, directory, label, cancellationToken);
        } catch(InvalidOperationException ex) {
            return ChatCommandResult.Text($"⚠️ No pude crear la pestaña en herdr: {ex.Message}");
        }

        _createdSessions.Add(paneId);
        var startError = await StartClaudeAsync(paneId, label, cancellationToken);
        if(startError != null) {
            return ChatCommandResult.Text($"⚠️ Creé la pestaña «{label}», pero Claude Code no arrancó: {startError}. Revísala en herdr.");
        }

        return await ReplyWithTopicAsync(paneId, label, directory, cancellationToken);
    }

    /// <summary>
    /// La carpeta, ya resuelta y dentro de la raíz, o null con el motivo. Primero se busca como repo del catálogo
    /// (Workspaces:Repositories); si no, como ruta completa o relativa a la raíz.
    /// </summary>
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

    /// <summary>La ruta absoluta con cada enlace simbólico o junction resuelto a su destino final.</summary>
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
        return path.Equals(root, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>El configurado; si no hay, el de la sesión enfocada o la de actividad más reciente; si no, el que elija herdr.</summary>
    private async Task<string> ChooseWorkspaceAsync(HerdrSessionsOptions options, CancellationToken cancellationToken) {
        if(!string.IsNullOrWhiteSpace(options.CreateSessionsWorkspaceId)) {
            return options.CreateSessionsWorkspaceId.Trim();
        }

        var agents = await _herdrClient.ListAgentsAsync(cancellationToken);
        var recent = agents.FirstOrDefault(a => a.Focused) ?? agents.MaxBy(a => a.StateSeq);
        return recent?.WorkspaceId ?? string.Empty;
    }

    /// <summary>Arranca Claude y, mientras arranca, acepta el aviso de confianza de la carpeta. Null si quedó andando.</summary>
    private async Task<string?> StartClaudeAsync(string paneId, string label, CancellationToken cancellationToken) {
        var started = 0;
        var trust = Task.Run(() => AcceptTrustAsync(paneId, () => Volatile.Read(ref started) == 1, cancellationToken), cancellationToken);
        string? startError = null;
        try {
            await _herdrClient.StartAgentAsync(paneId, $"{Slug(label)}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(2)).ToLowerInvariant()}", cancellationToken);
        } catch(InvalidOperationException ex) {
            startError = ex.Message;
        }

        Volatile.Write(ref started, 1);
        var trusted = await trust;
        if(trusted) {
            _logger.LogInformation("/nuevo: acepté el aviso de confianza de la carpeta en {PaneId}.", paneId);
        }

        return startError != null && !trusted ? startError : null;
    }

    /// <summary>
    /// Mira la pantalla mientras Claude arranca y una vez más cuando herdr avisa que terminó. Antes del Enter confirma
    /// que el cursor quedó en «sí»: un Enter sobre «No, exit» cerraría Claude.
    /// </summary>
    private async Task<bool> AcceptTrustAsync(string paneId, Func<bool> started, CancellationToken cancellationToken) {
        var deadline = _timeProvider.GetUtcNow() + TrustWait;
        var last = false;
        while(!last && _timeProvider.GetUtcNow() < deadline) {
            last = started();
            var dialog = TrustDialog.Read(await ReadScreenAsync(paneId, cancellationToken));
            if(dialog != null) {
                try {
                    if(!dialog.OnYes) {
                        await _herdrClient.SendKeysAsync(paneId, dialog.Keys, cancellationToken);
                        await Task.Delay(CursorSettle, _timeProvider, cancellationToken);
                        if(TrustDialog.Read(await ReadScreenAsync(paneId, cancellationToken)) is not { OnYes: true }) {
                            return false;
                        }
                    }

                    await _herdrClient.SendKeysAsync(paneId, ["enter"], cancellationToken);
                    return true;
                } catch(InvalidOperationException ex) {
                    _logger.LogWarning(ex, "/nuevo: no pude contestar el aviso de confianza en {PaneId}.", paneId);
                    return false;
                }
            }

            if(!last) {
                await Task.Delay(PollInterval, _timeProvider, cancellationToken);
            }
        }

        return false;
    }

    private async Task<string> ReadScreenAsync(string paneId, CancellationToken cancellationToken) {
        try {
            return await _herdrClient.ReadAsync(paneId, TrustScreenLines, HerdrReadSource.Visible, cancellationToken);
        } catch(InvalidOperationException) {
            return string.Empty;
        }
    }

    private async Task<ChatCommandResult> ReplyWithTopicAsync(string paneId, string label, string directory, CancellationToken cancellationToken) {
        var (session, sessions) = await WaitForSessionAsync(paneId, cancellationToken);
        if(session == null) {
            return ChatCommandResult.Text($"✅ Abrí «{label}» en {directory}. Todavía no aparece en herdr: búscala en un momento con /agentes.");
        }

        var forum = _forumOptions.CurrentValue;
        if(forum.IsForumEnabled) {
            try {
                var topic = (await _topics.SyncAsync(sessions, cancellationToken)).FirstOrDefault(t => t.Session.Agent.PaneId == paneId);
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
        for(var attempt = 0; attempt < SessionWaitAttempts; attempt++) {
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
        return label.Length > MaxLabelChars ? label[..MaxLabelChars].TrimEnd() : label;
    }

    private static string Slug(string label) {
        var slug = new string(label.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray()).Trim('-');
        return slug.Length == 0 ? "sesion" : slug;
    }

    [GeneratedRegex(@"[^\p{L}\p{Nd} _-]")]
    private static partial Regex LabelPattern();
}
