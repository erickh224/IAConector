using System.Text.RegularExpressions;
using IAConector.Abstractions.Herdr;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Mantiene abierta la sesión controlador (Herdr:Controller). Si falta en <see cref="MissingChecksBeforeCreate"/>
/// revisiones seguidas, sin un fallo entre ellas (al prender el PC herdr tarda en restaurar sus pestañas), abre una
/// pestaña con ese nombre en la carpeta configurada, arranca Claude Code y acepta solo su aviso de confianza, como
/// /nuevo. Una pestaña con ese nombre pero sin agente no se toca ni se duplica. Si Claude no arranca, cierra la pestaña
/// que abrió. Ante fallos espera el doble cada vez y avisa en el log una vez por racha y una vez al recuperarse.
/// </summary>
internal sealed partial class HerdrControllerKeeper : IHerdrControllerKeeper {

    internal const int MissingChecksBeforeCreate = 2;

    private const int MinCheckSeconds = 15;
    private const int MaxBackoffDoublings = 10;
    private const int SessionWaitAttempts = 20;

    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(30);

    private readonly IHerdrClient _herdrClient;
    private readonly ClaudeSessionLauncher _launcher;
    private readonly HerdrControllerIdentity _identity;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHerdrTopicSynchronizer _topics;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrControllerKeeper> _logger;
    private int _missingChecks;
    private int _failures;
    private string? _reportedProblem;
    private bool _idleTabReported;

    public HerdrControllerKeeper(
        IHerdrClient herdrClient,
        ClaudeSessionLauncher launcher,
        HerdrControllerIdentity identity,
        IServiceScopeFactory scopeFactory,
        IHerdrTopicSynchronizer topics,
        IOptionsMonitor<HerdrSessionsOptions> options,
        TimeProvider timeProvider,
        ILogger<HerdrControllerKeeper> logger) {
        _herdrClient = herdrClient;
        _launcher = launcher;
        _identity = identity;
        _scopeFactory = scopeFactory;
        _topics = topics;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Cada cuánto se busca la sesión recién abierta en herdr para guardar su terminal y crear su tema.</summary>
    internal TimeSpan SessionWaitInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    public async Task<TimeSpan> CheckAsync(CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        var controller = options.Controller;
        var interval = TimeSpan.FromSeconds(Math.Max(MinCheckSeconds, controller.CheckIntervalSeconds));
        if(!options.Enabled || !controller.Enabled) {
            Reset();
            return interval;
        }

        var folder = Validate(options, controller, out var problem);
        if(folder == null) {
            _identity.Active = false;
            _identity.TerminalId = string.Empty;
            if(!string.Equals(problem, _reportedProblem, StringComparison.Ordinal)) {
                _reportedProblem = problem;
                _logger.LogError("Sesión controlador desactivada: {Problem}", problem);
            }

            return interval;
        }

        _reportedProblem = null;
        _identity.Active = true;
        try {
            await EnsureAsync(controller.Name.Trim(), folder, controller, cancellationToken);
        } catch(InvalidOperationException ex) {
            _missingChecks = 0;
            _failures++;
            if(_failures == 1) {
                _logger.LogError("No pude mantener abierta la sesión controlador «{Name}»: {Error}. Reintento cada vez más espaciado y no repito este aviso.", controller.Name.Trim(), ex.Message);
            } else {
                _logger.LogDebug("La sesión controlador sigue fallando: {Error}", ex.Message);
            }

            return Backoff(interval);
        }

        if(_failures > 0) {
            _failures = 0;
            _logger.LogInformation("La sesión controlador «{Name}» volvió a quedar bajo control.", controller.Name.Trim());
        }

        return interval;
    }

    private async Task EnsureAsync(string name, string folder, HerdrControllerOptions controller, CancellationToken cancellationToken) {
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
            _idleTabReported = false;
            return;
        }

        _identity.TerminalId = string.Empty;
        if(tabs.Any(t => HerdrControllerIdentity.IsNamed(t.Label, name))) {
            _missingChecks = 0;
            if(!_idleTabReported) {
                _idleTabReported = true;
                _logger.LogWarning("Hay una pestaña «{Name}» en herdr sin Claude Code: no abro otra. Arranca Claude en ella o ciérrala para que la vuelva a abrir.", name);
            }

            return;
        }

        _idleTabReported = false;
        if(++_missingChecks < MissingChecksBeforeCreate) {
            return;
        }

        _missingChecks = 0;
        await CreateAsync(name, folder, controller, cancellationToken);
    }

    private async Task CreateAsync(string name, string folder, HerdrControllerOptions controller, CancellationToken cancellationToken) {
        _logger.LogInformation("No está la sesión controlador «{Name}»: la abro en {Folder}.", name, folder);
        var workspace = await HerdrWorkspaceChooser.ChooseAsync(_herdrClient, controller.WorkspaceId, cancellationToken);
        var paneId = await _herdrClient.CreateTabAsync(workspace, folder, name, cancellationToken);
        var startError = await _launcher.StartAsync(paneId, name, cancellationToken);
        if(startError != null) {
            await CloseOpenedTabAsync(name, cancellationToken);
            throw new InvalidOperationException($"Claude Code no arrancó en la pestaña que abrí ({startError})");
        }

        _logger.LogInformation("Abrí la sesión controlador «{Name}» en {PaneId}.", name, paneId);
        await LinkTopicAsync(paneId, cancellationToken);
    }

    /// <summary>Antes de abrirla no había ninguna pestaña con ese nombre: la que hay ahora es la que se abrió.</summary>
    private async Task CloseOpenedTabAsync(string name, CancellationToken cancellationToken) {
        try {
            foreach(var tab in (await _herdrClient.ListTabsAsync(cancellationToken) ?? []).Where(t => HerdrControllerIdentity.IsNamed(t.Label, name))) {
                await _herdrClient.CloseTabAsync(tab.TabId, cancellationToken);
            }
        } catch(InvalidOperationException ex) {
            _logger.LogWarning("No pude cerrar la pestaña «{Name}» donde Claude Code no arrancó: {Error}", name, ex.Message);
        }
    }

    private async Task LinkTopicAsync(string paneId, CancellationToken cancellationToken) {
        for(var attempt = 0; attempt < SessionWaitAttempts; attempt++) {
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
                _identity.TerminalId = session.Agent.TerminalId;
                try {
                    await _topics.SyncAsync(sessions, cancellationToken);
                } catch(Exception ex) when(ex is InvalidOperationException or HttpRequestException) {
                    _logger.LogWarning(ex, "No pude crear ahora el tema de la sesión controlador; lo crea la vigilancia de actividad.");
                }

                return;
            }

            await Task.Delay(SessionWaitInterval, _timeProvider, cancellationToken);
        }
    }

    /// <summary>La carpeta ya resuelta y dentro de la raíz permitida, o null con el motivo.</summary>
    private static string? Validate(HerdrSessionsOptions options, HerdrControllerOptions controller, out string? problem) {
        problem = null;
        if(!NamePattern().IsMatch(controller.Name.Trim())) {
            problem = $"Herdr:Controller:Name «{controller.Name}» debe tener de 1 a 30 letras, números, espacios, _ o -.";
            return null;
        }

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
        var delay = interval * Math.Pow(2, Math.Min(_failures, MaxBackoffDoublings));
        var capped = delay < MaxBackoff ? delay : MaxBackoff;
        return capped > interval ? capped : interval;
    }

    private void Reset() {
        _missingChecks = 0;
        _failures = 0;
        _reportedProblem = null;
        _idleTabReported = false;
        _identity.Active = false;
        _identity.TerminalId = string.Empty;
    }

    [GeneratedRegex(@"^[\p{L}\p{Nd} _-]{1,30}$")]
    private static partial Regex NamePattern();
}
