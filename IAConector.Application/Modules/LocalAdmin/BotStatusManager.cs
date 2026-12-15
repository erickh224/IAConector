using System.Diagnostics;
using IAConector.Abstractions.Diagnostics;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Options;
using IAConector.Application.Services.Hosting;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.LocalAdmin;

internal class BotStatusManager : IBotStatusManager {

    public static readonly TimeSpan HerdrProbeTimeout = TimeSpan.FromSeconds(3);

    private const int _maxHerdrErrorLength = 200;

    private readonly IHerdrClient _herdrClient;
    private readonly IOptionsMonitor<HerdrSessionsOptions> _herdrOptions;
    private readonly HerdrControllerIdentity _controller;
    private readonly IAccessAdministrationManager _administration;
    private readonly AdminPinFile _pin;
    private readonly BotHealth _health;
    private readonly TimeProvider _timeProvider;

    public BotStatusManager(
        IHerdrClient herdrClient,
        IOptionsMonitor<HerdrSessionsOptions> herdrOptions,
        HerdrControllerIdentity controller,
        IAccessAdministrationManager administration,
        AdminPinFile pin,
        BotHealth health,
        TimeProvider timeProvider) {
        _herdrClient = herdrClient;
        _herdrOptions = herdrOptions;
        _controller = controller;
        _administration = administration;
        _pin = pin;
        _health = health;
        _timeProvider = timeProvider;
    }

    public async Task<BotStatusInfo> GetAsync(CancellationToken cancellationToken = default) {
        DateTimeOffset startedAt;
        using(var process = Process.GetCurrentProcess()) {
            startedAt = new DateTimeOffset(process.StartTime.ToUniversalTime(), TimeSpan.Zero);
        }

        var uptime = _timeProvider.GetUtcNow() - startedAt;
        var options = _herdrOptions.CurrentValue;
        return new BotStatusInfo(
            AppVersion.Current,
            Environment.ProcessId,
            startedAt,
            Math.Max(0, (long)uptime.TotalSeconds),
            _health.Telegram,
            await ProbeHerdrAsync(options, cancellationToken),
            Controller(options),
            await _administration.CountPendingAsync(cancellationToken),
            _pin.State().Configured,
            _health.LastError);
    }

    private async Task<HerdrStatusInfo> ProbeHerdrAsync(HerdrSessionsOptions options, CancellationToken cancellationToken) {
        if(!options.Enabled) {
            return new HerdrStatusInfo(false, null, null, null);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(HerdrProbeTimeout);
        try {
            var agents = await _herdrClient.ListAgentsAsync(timeout.Token);
            return new HerdrStatusInfo(true, true, agents.Count, null);
        } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
            return new HerdrStatusInfo(true, false, null, $"herdr no respondió en {HerdrProbeTimeout.TotalSeconds:0} s");
        } catch(Exception ex) when(ex is not OperationCanceledException) {
            var message = ex.Message.ReplaceLineEndings(" ").Trim();
            return new HerdrStatusInfo(true, false, null, message.Length <= _maxHerdrErrorLength ? message : message[..(_maxHerdrErrorLength - 1)] + "…");
        }
    }

    private ControllerStatusInfo Controller(HerdrSessionsOptions options) {
        var controller = options.Controller;
        var resolved = _controller.NameOr(controller);
        var name = resolved.Length > 0 ? resolved : "nombre del bot";
        if(!options.Enabled || !controller.Enabled) {
            return new ControllerStatusInfo(false, name, ControllerStates.Disabled);
        }

        if(!_controller.Active) {
            return new ControllerStatusInfo(true, name, ControllerStates.Unavailable);
        }

        return new ControllerStatusInfo(true, name, _controller.TerminalId.Length > 0 ? ControllerStates.Open : ControllerStates.Missing);
    }
}
