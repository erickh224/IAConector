using IAConector.Abstractions.Herdr;
using IAConector.Infra.Herdr.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Herdr;

/// <summary>
/// Comparte por un momento los listados de herdr (agentes, pestañas, workspaces) entre todos los que los piden: cada
/// listado lanza un proceso de herdr y varios componentes los piden cada pocos segundos. Cualquier escritura (prompt,
/// teclas, texto, crear o cerrar) invalida los listados, así que nadie ve un estado anterior a su propio cambio.
/// </summary>
internal sealed class CachingHerdrClient : IHerdrClient {

    private readonly IHerdrClient _inner;
    private readonly IOptionsMonitor<HerdrClientOptions> _options;
    private readonly HerdrListingSnapshot<IReadOnlyList<HerdrAgent>> _agents;
    private readonly HerdrListingSnapshot<IReadOnlyList<HerdrTab>> _tabs;
    private readonly HerdrListingSnapshot<IReadOnlyList<HerdrWorkspace>> _workspaces;

    public CachingHerdrClient(IHerdrClient inner, IOptionsMonitor<HerdrClientOptions> options, TimeProvider timeProvider) {
        _inner = inner;
        _options = options;
        _agents = new HerdrListingSnapshot<IReadOnlyList<HerdrAgent>>(timeProvider);
        _tabs = new HerdrListingSnapshot<IReadOnlyList<HerdrTab>>(timeProvider);
        _workspaces = new HerdrListingSnapshot<IReadOnlyList<HerdrWorkspace>>(timeProvider);
    }

    private TimeSpan Lifetime => TimeSpan.FromMilliseconds(Math.Max(0, _options.CurrentValue.ListCacheMilliseconds));

    public Task<IReadOnlyList<HerdrAgent>> ListAgentsAsync(CancellationToken cancellationToken = default) {
        return _agents.GetAsync(_inner.ListAgentsAsync, Lifetime, cancellationToken);
    }

    public Task<IReadOnlyList<HerdrTab>> ListTabsAsync(CancellationToken cancellationToken = default) {
        return _tabs.GetAsync(_inner.ListTabsAsync, Lifetime, cancellationToken);
    }

    public Task<IReadOnlyList<HerdrWorkspace>> ListWorkspacesAsync(CancellationToken cancellationToken = default) {
        return _workspaces.GetAsync(_inner.ListWorkspacesAsync, Lifetime, cancellationToken);
    }

    public Task<string> ReadAsync(string paneId, int lines, HerdrReadSource source, CancellationToken cancellationToken = default) {
        return _inner.ReadAsync(paneId, lines, source, cancellationToken);
    }

    public Task PromptAsync(string paneId, string text, CancellationToken cancellationToken = default) {
        return WriteAsync(() => _inner.PromptAsync(paneId, text, cancellationToken));
    }

    public Task SendKeysAsync(string paneId, IReadOnlyList<string> keys, CancellationToken cancellationToken = default) {
        return WriteAsync(() => _inner.SendKeysAsync(paneId, keys, cancellationToken));
    }

    public Task SendTextAsync(string paneId, string text, CancellationToken cancellationToken = default) {
        return WriteAsync(() => _inner.SendTextAsync(paneId, text, cancellationToken));
    }

    public Task<string> CreateTabAsync(string workspaceId, string cwd, string label, CancellationToken cancellationToken = default) {
        return WriteAsync(() => _inner.CreateTabAsync(workspaceId, cwd, label, cancellationToken));
    }

    public Task StartAgentAsync(string paneId, string name, CancellationToken cancellationToken = default) {
        return WriteAsync(() => _inner.StartAgentAsync(paneId, name, cancellationToken));
    }

    public Task CloseTabAsync(string tabId, CancellationToken cancellationToken = default) {
        return WriteAsync(() => _inner.CloseTabAsync(tabId, cancellationToken));
    }

    private void Invalidate() {
        _agents.Invalidate();
        _tabs.Invalidate();
        _workspaces.Invalidate();
    }

    private async Task WriteAsync(Func<Task> write) {
        try {
            await write();
        } finally {
            Invalidate();
        }
    }

    private async Task<TResult> WriteAsync<TResult>(Func<Task<TResult>> write) {
        try {
            return await write();
        } finally {
            Invalidate();
        }
    }
}
