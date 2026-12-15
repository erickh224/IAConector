using IAConector.Application.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.HerdrSessions;

internal sealed class HerdrControllerSessionManager : IHerdrControllerSessionManager {

    private readonly IHerdrSessionManager _sessions;
    private readonly HerdrControllerIdentity _identity;
    private readonly HerdrSessionsOptions _options;
    private readonly ILogger<HerdrControllerSessionManager> _logger;

    public HerdrControllerSessionManager(
        IHerdrSessionManager sessions,
        HerdrControllerIdentity identity,
        IOptions<HerdrSessionsOptions> options,
        ILogger<HerdrControllerSessionManager> logger) {
        _sessions = sessions;
        _identity = identity;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<HerdrControllerTarget?> FindForPrivateChatAsync(CancellationToken cancellationToken = default) {
        var controller = _options.Controller;
        if(!_options.Enabled || !controller.Enabled || !controller.AnswerPrivateChat) {
            return null;
        }

        var name = controller.Name.Trim();
        if(!_identity.Active) {
            return new HerdrControllerTarget(name, null);
        }

        IReadOnlyList<HerdrSession> sessions;
        try {
            sessions = await _sessions.ListAsync(cancellationToken);
        } catch(InvalidOperationException ex) {
            _logger.LogWarning("No pude buscar la sesión controlador «{Name}» en herdr: {Error}", name, ex.Message);
            return new HerdrControllerTarget(name, null);
        }

        var known = _identity.TerminalId;
        var session = sessions
            .Where(s => s.Writable && _identity.Matches(s.Agent, s.TabLabel, controller))
            .OrderByDescending(s => known.Length > 0 && string.Equals(s.Agent.TerminalId, known, StringComparison.Ordinal))
            .FirstOrDefault();
        return new HerdrControllerTarget(name, session);
    }
}
