using IAConector.Abstractions.Chat;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.Identity;

public interface IAccessRequestNotifier {
    /// <summary>Le avisa a cada owner de Telegram, en su chat privado, que alguien pidió acceso, con los botones para decidir.</summary>
    Task NotifyOwnersAsync(ChatIdentity identity, CancellationToken cancellationToken = default);

    /// <summary>True la primera vez que se llena el cupo de solicitudes, para avisarlo en el log una sola vez.</summary>
    bool TryClaimPendingFullWarning();

    void ResetPendingFullWarning();
}

public sealed class AccessRequestNotifier : IAccessRequestNotifier {

    private readonly IOptionsMonitor<ChatAccessOptions> _options;
    private readonly IEnumerable<IChatKeyboardPrompt> _keyboards;
    private readonly AccessButtons _buttons;
    private readonly ILogger<AccessRequestNotifier> _logger;
    private int _pendingFullWarned;

    public AccessRequestNotifier(IOptionsMonitor<ChatAccessOptions> options, IEnumerable<IChatKeyboardPrompt> keyboards, AccessButtons buttons, ILogger<AccessRequestNotifier> logger) {
        _options = options;
        _keyboards = keyboards;
        _buttons = buttons;
        _logger = logger;
    }

    public async Task NotifyOwnersAsync(ChatIdentity identity, CancellationToken cancellationToken = default) {
        var keyboard = _keyboards.FirstOrDefault(k => k.Channel == ChatChannel.Telegram);
        var owners = _options.CurrentValue.TelegramOwnerIds();
        if(keyboard == null || owners.Count == 0) {
            return;
        }

        var text = string.Join("\n", [
            "Alguien pide acceso al bot.",
            $"Nombre: {(string.IsNullOrWhiteSpace(identity.DisplayName) ? "sin nombre" : identity.DisplayName)}",
            $"Usuario: {(string.IsNullOrWhiteSpace(identity.Username) ? "sin @usuario" : "@" + identity.Username)}",
            $"Id: {identity.ExternalUserId}",
            $"Canal: {identity.Channel}",
            "",
            "Elige su rol. Si lo bloqueas, el bot lo ignora sin avisarle. También puedes decidir después con /acceso pendientes."
        ]);

        foreach(var owner in owners) {
            try {
                await keyboard.SendKeyboardAsync(owner, text, [_buttons.For(identity, owner)], null, cancellationToken);
            } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
                _logger.LogWarning("No pude avisarle al owner {Owner} de la solicitud de acceso de {Channel}/{UserId}: {Error}", owner, identity.Channel, identity.ExternalUserId, ex.Message);
            }
        }
    }

    public bool TryClaimPendingFullWarning() {
        return Interlocked.Exchange(ref _pendingFullWarned, 1) == 0;
    }

    public void ResetPendingFullWarning() {
        Interlocked.Exchange(ref _pendingFullWarned, 0);
    }
}
