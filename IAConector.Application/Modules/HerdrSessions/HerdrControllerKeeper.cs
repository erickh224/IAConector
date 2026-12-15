using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Herdr;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrControllerKeeper : IHerdrControllerKeeper {

    internal const int _missingChecksBeforeCreate = 2;

    private const int _minCheckSeconds = 15;
    private const int _maxBackoffDoublings = 10;
    private const int _sessionWaitAttempts = 20;
    private const int _maxAgentNameChars = 32;
    private const string _fallbackAgentName = "controlador";

    private static readonly TimeSpan _maxBackoff = TimeSpan.FromMinutes(30);

    private readonly IHerdrClient _herdrClient;
    private readonly ClaudeSessionLauncher _launcher;
    private readonly HerdrControllerIdentity _identity;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHerdrTopicSynchronizer _topics;
    private readonly IEnumerable<IChatBotProfile> _botProfiles;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrControllerKeeper> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _missingChecks;
    private int _failures;
    private string? _reportedProblem;
    private string? _botName;

    public HerdrControllerKeeper(
        IHerdrClient herdrClient,
        ClaudeSessionLauncher launcher,
        HerdrControllerIdentity identity,
        IServiceScopeFactory scopeFactory,
        IHerdrTopicSynchronizer topics,
        IEnumerable<IChatBotProfile> botProfiles,
        IOptionsMonitor<HerdrSessionsOptions> options,
        TimeProvider timeProvider,
        ILogger<HerdrControllerKeeper> logger) {
        _herdrClient = herdrClient;
        _launcher = launcher;
        _identity = identity;
        _scopeFactory = scopeFactory;
        _topics = topics;
        _botProfiles = botProfiles;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    internal TimeSpan SessionWaitInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    public async Task<TimeSpan> CheckAsync(CancellationToken cancellationToken = default) {
        await _gate.WaitAsync(cancellationToken);
        try {
            return await CheckLockedAsync(cancellationToken);
        } finally {
            _gate.Release();
        }
    }

    public async Task<HerdrControllerOpening> OpenNowAsync(CancellationToken cancellationToken = default) {
        await _gate.WaitAsync(cancellationToken);
        try {
            var options = _options.CurrentValue;
            var controller = options.Controller;
            if(!options.Enabled || !controller.Enabled) {
                return HerdrControllerOpening.Failed("la sesión controlador está apagada (Herdr:Controller:Enabled).");
            }

            var (name, folder, problem) = await PrepareAsync(options, controller, cancellationToken);
            if(folder == null) {
                return HerdrControllerOpening.Failed(problem!);
            }

            try {
                var paneId = await EnsureAsync(name, folder, controller, immediately: true, cancellationToken);
                var session = paneId == null ? null : await FindSessionAsync(paneId, cancellationToken);
                return session == null
                    ? HerdrControllerOpening.Failed("Claude Code arrancó, pero herdr todavía no muestra la sesión.")
                    : new HerdrControllerOpening(session, null);
            } catch(InvalidOperationException ex) {
                _logger.LogWarning("No pude abrir la sesión controlador «{Name}» para un mensaje: {Error}", name, ex.Message);
                return HerdrControllerOpening.Failed(ex.Message);
            }
        } finally {
            _gate.Release();
        }
    }

    private async Task<TimeSpan> CheckLockedAsync(CancellationToken cancellationToken) {
        var options = _options.CurrentValue;
        var controller = options.Controller;
        var interval = TimeSpan.FromSeconds(Math.Max(_minCheckSeconds, controller.CheckIntervalSeconds));
        if(!options.Enabled || !controller.Enabled) {
            Reset();
            return interval;
        }

        var (name, folder, problem) = await PrepareAsync(options, controller, cancellationToken);
        if(folder == null) {
            if(!string.Equals(problem, _reportedProblem, StringComparison.Ordinal)) {
                _reportedProblem = problem;
                _logger.LogError("Sesión controlador desactivada: {Problem}", problem);
            }

            return interval;
        }

        try {
            await EnsureAsync(name, folder, controller, immediately: false, cancellationToken);
        } catch(InvalidOperationException ex) {
            _missingChecks = 0;
            _failures++;
            if(_failures == 1) {
                _logger.LogError("No pude mantener abierta la sesión controlador «{Name}»: {Error}. Reintento cada vez más espaciado y no repito este aviso.", name, ex.Message);
            } else {
                _logger.LogDebug("La sesión controlador sigue fallando: {Error}", ex.Message);
            }

            return Backoff(interval);
        }

        if(_failures > 0) {
            _failures = 0;
            _logger.LogInformation("La sesión controlador «{Name}» volvió a quedar bajo control.", name);
        }

        return interval;
    }

    private async Task<(string Name, string? Folder, string? Problem)> PrepareAsync(HerdrSessionsOptions options, HerdrControllerOptions controller, CancellationToken cancellationToken) {
        var (name, problem) = await ResolveNameAsync(controller, cancellationToken);
        var folder = name == null ? null : ValidateFolder(options, controller, out problem);
        if(folder == null) {
            _identity.Active = false;
            _identity.TerminalId = string.Empty;
            return (name ?? string.Empty, null, problem);
        }

        _reportedProblem = null;
        _identity.Name = name!;
        _identity.Active = true;
        return (name!, folder, null);
    }

    private async Task<(string? Name, string? Problem)> ResolveNameAsync(HerdrControllerOptions controller, CancellationToken cancellationToken) {
        var configured = controller.Name?.Trim() ?? string.Empty;
        if(configured.Length > 0) {
            return HerdrControllerOptions.IsValidName(configured)
                ? (configured, null)
                : (null, $"Herdr:Controller:Name «{configured}» debe tener de 1 a 30 letras, números, espacios, _ o -.");
        }

        if(_botName == null) {
            foreach(var profile in _botProfiles) {
                try {
                    _botName = await profile.GetDisplayNameAsync(cancellationToken);
                } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
                    return (null, $"Herdr:Controller:Name está vacío y no pude leer el nombre del bot en Telegram ({ex.Message}); reintento en la próxima revisión.");
                }

                if(_botName != null) {
                    break;
                }
            }
        }

        if(_botName == null) {
            return (null, "Herdr:Controller:Name está vacío y no hay un bot de Telegram del que tomar el nombre.");
        }

        return HerdrControllerOptions.IsValidName(_botName)
            ? (_botName, null)
            : (null, $"Herdr:Controller:Name está vacío y el nombre del bot «{_botName}» no sirve para la pestaña: debe tener de 1 a 30 letras, números, espacios, _ o -. Pon uno en Herdr:Controller:Name.");
    }

    private async Task<string?> EnsureAsync(string name, string folder, HerdrControllerOptions controller, bool immediately, CancellationToken cancellationToken) {
        var agents = await _herdrClient.ListAgentsAsync(cancellationToken);
        var tabs = await _herdrClient.ListTabsAsync(cancellationToken) ?? [];
        var labels = tabs.GroupBy(t => t.TabId, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Label, StringComparer.Ordinal);
        var known = _identity.TerminalId;
        var present = agents
            .Where(a => _identity.Matches(a, labels.GetValueOrDefault(a.TabId, string.Empty), controller))
            .OrderByDescending(a => known.Length > 0 && string.Equals(a.TerminalId, known, StringComparison.Ordinal))
            .FirstOrDefault();
        if(present != null) {
            _identity.TerminalId = present.TerminalId;
            _missingChecks = 0;
            return present.PaneId;
        }

        _identity.TerminalId = string.Empty;
        if(!immediately && ++_missingChecks < _missingChecksBeforeCreate) {
            return null;
        }

        _missingChecks = 0;
        var namedTabs = tabs.Where(t => HerdrControllerIdentity.IsNamed(t.Label, name)).Select(t => t.TabId).ToHashSet(StringComparer.Ordinal);
        if(namedTabs.Count > 0 && await RestartInNamedTabAsync(namedTabs, name, folder, cancellationToken) is { } restartedPane) {
            return restartedPane;
        }

        return await CreateAsync(name, folder, controller, cancellationToken);
    }

    private async Task<string?> RestartInNamedTabAsync(IReadOnlySet<string> tabIds, string name, string folder, CancellationToken cancellationToken) {
        var panes = (await _herdrClient.ListPanesAsync(cancellationToken)).Where(p => tabIds.Contains(p.TabId)).ToList();
        if(panes.FirstOrDefault(p => p.HasAgent) is { } withAgent) {
            return withAgent.PaneId;
        }

        var pane = panes.FirstOrDefault(p => IsInFolder(p.Cwd, folder));
        if(pane == null) {
            _logger.LogWarning("Hay una pestaña «{Name}» sin Claude Code, pero su terminal no está en {Folder}: no la toco y abro otra.", name, folder);
            return null;
        }

        var startError = await _launcher.StartAsync(pane.PaneId, AgentName(name), cancellationToken);
        if(startError != null) {
            _logger.LogWarning("La pestaña «{Name}» ({TabId}) quedó sin Claude Code y no pude arrancarlo ahí ({Error}): no la toco y abro otra.", name, pane.TabId, startError);
            return null;
        }

        _logger.LogInformation("La pestaña «{Name}» ({TabId}) había quedado sin Claude Code: lo volví a arrancar en {PaneId}.", name, pane.TabId, pane.PaneId);
        await LinkTopicAsync(pane.PaneId, cancellationToken);
        return pane.PaneId;
    }

    private static bool IsInFolder(string cwd, string folder) {
        return cwd.Length > 0 && SessionFilePaths.ResolveReal(cwd) is { } real && SessionFilePaths.IsUnder(real, folder);
    }

    internal static string AgentName(string name) {
        var slug = new string(name.Trim().ToLowerInvariant().Select(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_' or '-' ? c : '-').ToArray()).Trim('-');
        slug = slug.Length > _maxAgentNameChars ? slug[.._maxAgentNameChars].TrimEnd('-') : slug;
        return slug.Length > 0 && slug[0] is >= 'a' and <= 'z' ? slug : _fallbackAgentName;
    }

    private async Task<string> CreateAsync(string name, string folder, HerdrControllerOptions controller, CancellationToken cancellationToken) {
        _logger.LogInformation("No está la sesión controlador «{Name}»: la abro en {Folder}.", name, folder);
        var workspace = await HerdrWorkspaceChooser.ChooseAsync(_herdrClient, controller.WorkspaceId, cancellationToken);
        var paneId = await _herdrClient.CreateTabAsync(workspace, folder, name, cancellationToken);
        var startError = await _launcher.StartAsync(paneId, AgentName(name), cancellationToken);
        if(startError != null) {
            await CloseOpenedTabAsync(paneId, name, cancellationToken);
            throw new InvalidOperationException($"Claude Code no arrancó en la pestaña que abrí ({startError})");
        }

        _logger.LogInformation("Abrí la sesión controlador «{Name}» en {PaneId}.", name, paneId);
        await LinkTopicAsync(paneId, cancellationToken);
        return paneId;
    }

    private async Task CloseOpenedTabAsync(string paneId, string name, CancellationToken cancellationToken) {
        try {
            var opened = (await _herdrClient.ListPanesAsync(cancellationToken)).FirstOrDefault(p => string.Equals(p.PaneId, paneId, StringComparison.OrdinalIgnoreCase));
            if(opened != null && opened.TabId.Length > 0) {
                await _herdrClient.CloseTabAsync(opened.TabId, cancellationToken);
            }
        } catch(InvalidOperationException ex) {
            _logger.LogWarning("No pude cerrar la pestaña «{Name}» donde Claude Code no arrancó: {Error}", name, ex.Message);
        }
    }

    private async Task LinkTopicAsync(string paneId, CancellationToken cancellationToken) {
        var (session, sessions) = await WaitForSessionAsync(paneId, cancellationToken);
        if(session == null) {
            return;
        }

        _identity.TerminalId = session.Agent.TerminalId;
        try {
            await _topics.SyncAsync(sessions, cancellationToken);
        } catch(Exception ex) when(ex is InvalidOperationException or HttpRequestException) {
            _logger.LogWarning(ex, "No pude crear ahora el tema de la sesión controlador; lo crea la vigilancia de actividad.");
        }
    }

    private async Task<HerdrSession?> FindSessionAsync(string paneId, CancellationToken cancellationToken) {
        return (await WaitForSessionAsync(paneId, cancellationToken)).Session;
    }

    private async Task<(HerdrSession? Session, IReadOnlyList<HerdrSession> Sessions)> WaitForSessionAsync(string paneId, CancellationToken cancellationToken) {
        for(var attempt = 0; attempt < _sessionWaitAttempts; attempt++) {
            IReadOnlyList<HerdrSession> sessions;
            try {
                using var scope = _scopeFactory.CreateScope();
                sessions = await scope.ServiceProvider.GetRequiredService<IHerdrSessionManager>().ListAsync(cancellationToken);
            } catch(InvalidOperationException ex) {
                _logger.LogDebug(ex, "herdr no listó las sesiones todavía.");
                sessions = [];
            }

            var session = sessions.FirstOrDefault(s => string.Equals(s.Agent.PaneId, paneId, StringComparison.OrdinalIgnoreCase));
            if(session != null) {
                return (session, sessions);
            }

            await Task.Delay(SessionWaitInterval, _timeProvider, cancellationToken);
        }

        return (null, []);
    }

    private static string? ValidateFolder(HerdrSessionsOptions options, HerdrControllerOptions controller, out string? problem) {
        problem = null;
        if(string.IsNullOrWhiteSpace(options.AllowedRootPath) || SessionFilePaths.ResolveReal(options.AllowedRootPath) is not { } root) {
            problem = "falta Herdr:AllowedRootPath o no se puede resolver.";
            return null;
        }

        var configured = controller.Folder.Trim();
        var requested = configured.Length == 0 ? root : Path.IsPathRooted(configured) ? configured : Path.Combine(root, configured);
        var folder = SessionFilePaths.ResolveReal(requested);
        if(folder == null) {
            problem = $"no pude resolver Herdr:Controller:Folder «{requested}».";
        } else if(!SessionFilePaths.IsUnder(folder, root)) {
            problem = $"Herdr:Controller:Folder «{folder}» está fuera de Herdr:AllowedRootPath ({root}).";
        } else if(!Directory.Exists(folder)) {
            problem = $"Herdr:Controller:Folder «{folder}» no existe.";
        }

        return problem == null ? folder : null;
    }

    private TimeSpan Backoff(TimeSpan interval) {
        var delay = interval * Math.Pow(2, Math.Min(_failures, _maxBackoffDoublings));
        var capped = delay < _maxBackoff ? delay : _maxBackoff;
        return capped > interval ? capped : interval;
    }

    private void Reset() {
        _missingChecks = 0;
        _failures = 0;
        _reportedProblem = null;
        _identity.Active = false;
        _identity.TerminalId = string.Empty;
    }
}
