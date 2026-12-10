using IAConector.Application.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>Ubica el transcript de una sesión de Claude Code en la carpeta configurada (Herdr:ClaudeProjectsPath).</summary>
internal class ClaudeTranscriptLocator {

    private readonly IOptionsMonitor<HerdrSessionsOptions> _options;

    public ClaudeTranscriptLocator(IOptionsMonitor<HerdrSessionsOptions> options) {
        _options = options;
    }

    public virtual string? Find(string agentSessionId) {
        var configured = _options.CurrentValue.ClaudeProjectsPath;
        var root = string.IsNullOrWhiteSpace(configured) ? ClaudeTranscript.DefaultProjectsRoot : configured.Trim();
        return ClaudeTranscript.FindPath(root, agentSessionId);
    }
}
