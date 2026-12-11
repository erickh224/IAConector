using IAConector.Application.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Ubica el transcript de una sesión de Claude Code en la carpeta configurada (Herdr:ClaudeProjectsPath). Si la carpeta
/// no se puede recorrer, avisa una vez en el log (se busca en cada ciclo de cada sesión) y otra cuando vuelve a encontrar uno.
/// </summary>
internal class ClaudeTranscriptLocator {

    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;
    private readonly ILogger<ClaudeTranscriptLocator> _logger;
    private int _unreadable;

    public ClaudeTranscriptLocator(IOptionsMonitor<HerdrSessionsOptions> options, ILogger<ClaudeTranscriptLocator>? logger = null) {
        _options = options;
        _logger = logger ?? NullLogger<ClaudeTranscriptLocator>.Instance;
    }

    internal Func<string, IEnumerable<string>>? ListProjects { get; init; }

    public virtual string? Find(string agentSessionId) {
        var configured = _options.CurrentValue.ClaudeProjectsPath;
        var root = string.IsNullOrWhiteSpace(configured) ? ClaudeTranscript.DefaultProjectsRoot : configured.Trim();
        var failed = false;
        var found = ClaudeTranscript.FindPath(root, agentSessionId, ex => {
            failed = true;
            if(Interlocked.Exchange(ref _unreadable, 1) == 0) {
                _logger.LogWarning("No puedo recorrer la carpeta de transcripts {Root} ({Error}): las respuestas salen de la pantalla hasta que se pueda. No repito este aviso.", root, ex.Message);
            }
        }, ListProjects);

        if(!failed && found != null && Interlocked.Exchange(ref _unreadable, 0) == 1) {
            _logger.LogInformation("La carpeta de transcripts {Root} se puede recorrer de nuevo.", root);
        }

        return found;
    }
}
