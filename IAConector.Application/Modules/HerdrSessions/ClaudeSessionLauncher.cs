using IAConector.Abstractions.Herdr;
using IAConector.Application.Modules.ChatCommands;
using Microsoft.Extensions.Logging;

namespace IAConector.Application.Modules.HerdrSessions;

/// <summary>
/// Arranca Claude Code en un pane recién creado y, mientras arranca, acepta el aviso «¿confías en esta carpeta?».
/// Quien lo llama abrió ese pane en una carpeta ya validada dentro de Herdr:AllowedRootPath: solo por eso se acepta el
/// aviso sin preguntar.
/// </summary>
internal sealed class ClaudeSessionLauncher {

    private const int TrustScreenLines = 40;

    private static readonly TimeSpan TrustWait = TimeSpan.FromSeconds(75);
    private static readonly TimeSpan CursorSettle = TimeSpan.FromMilliseconds(400);

    private readonly IHerdrClient _herdrClient;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ClaudeSessionLauncher> _logger;

    public ClaudeSessionLauncher(IHerdrClient herdrClient, TimeProvider timeProvider, ILogger<ClaudeSessionLauncher> logger) {
        _herdrClient = herdrClient;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>Cada cuánto se mira la pantalla buscando el aviso de confianza mientras Claude arranca.</summary>
    internal TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Null si Claude quedó andando; si no, el motivo.</summary>
    public async Task<string?> StartAsync(string paneId, string agentName, CancellationToken cancellationToken) {
        var started = 0;
        var trust = Task.Run(() => AcceptTrustAsync(paneId, () => Volatile.Read(ref started) == 1, cancellationToken), cancellationToken);
        string? startError = null;
        try {
            await _herdrClient.StartAgentAsync(paneId, agentName, cancellationToken);
        } catch(InvalidOperationException ex) {
            startError = ex.Message;
        }

        Volatile.Write(ref started, 1);
        var trusted = await trust;
        if(trusted) {
            _logger.LogInformation("Acepté el aviso de confianza de la carpeta en {PaneId}.", paneId);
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
                    _logger.LogWarning(ex, "No pude contestar el aviso de confianza en {PaneId}.", paneId);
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
}
