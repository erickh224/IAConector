using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.Identity;

internal class AccessAdministrationManager : IAccessAdministrationManager {

    public const int MaxListed = 100;

    private static readonly SemaphoreSlim _changeGate = new(1, 1);

    private readonly IChatIdentityManager _identityManager;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly ChatAccessOptions _options;
    private readonly ILogger<AccessAdministrationManager> _logger;

    public AccessAdministrationManager(IChatIdentityManager identityManager, IEnumerable<IChatOutboundClient> outboundClients, IOptions<ChatAccessOptions> options, ILogger<AccessAdministrationManager> logger) {
        _identityManager = identityManager;
        _outboundClients = outboundClients;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<IReadOnlyList<AccessPerson>> ListAsync(bool pendingOnly, int limit, CancellationToken cancellationToken = default) {
        var identities = await _identityManager.ListIdentitiesAsync(pendingOnly, Math.Clamp(limit, 1, MaxListed), cancellationToken);
        return identities.Select(ToPerson).ToList();
    }

    public Task<int> CountPendingAsync(CancellationToken cancellationToken = default) {
        return _identityManager.CountPendingAsync(cancellationToken);
    }

    public async Task<AccessChange> ApplyAsync(AccessCommand command, AccessActor actor, CancellationToken cancellationToken = default) {
        AccessChange change;
        await _changeGate.WaitAsync(cancellationToken);
        try {
            change = await ChangeAsync(command, actor, cancellationToken);
        } finally {
            _changeGate.Release();
        }

        if(change.Outcome != AccessChangeOutcome.Changed) {
            return change;
        }

        var updated = change.Person!;
        _logger.LogInformation("Acceso cambiado por {Actor}: {Channel}/{UserId} → {Operation:l} ({Role:l}, {State:l}).",
            actor.Name, updated.Channel, updated.ExternalUserId, command.Operation.ToString(), updated.Role ?? "sin rol", updated.State);

        if(GrantsRole(command.Operation) && change.WasWaiting) {
            await WelcomeAsync(updated, cancellationToken);
        }

        if(actor.IsLocal) {
            await NotifyOwnersAsync(LocalChangeNotice(command.Operation, updated), cancellationToken);
        }

        return change;
    }

    public bool IsProtected(AccessPerson person, AccessActor actor) {
        var isSelf = (actor.Channel != null && string.Equals(person.Channel, actor.Channel, StringComparison.OrdinalIgnoreCase) && person.ExternalUserId == actor.ExternalUserId)
            || (person.PrincipalId != null && person.PrincipalId == actor.PrincipalId);
        return isSelf || person.IsOwner;
    }

    private async Task<AccessChange> ChangeAsync(AccessCommand command, AccessActor actor, CancellationToken cancellationToken) {
        var identity = await _identityManager.GetIdentityAsync(command.PersonId, cancellationToken);
        if(identity == null) {
            return new AccessChange(AccessChangeOutcome.NotFound, null);
        }

        var person = ToPerson(identity);
        if(command.ExpectedVersion != null && !string.Equals(command.ExpectedVersion, person.Version, StringComparison.Ordinal)) {
            return new AccessChange(AccessChangeOutcome.Stale, person);
        }

        if(IsProtected(person, actor)) {
            return new AccessChange(AccessChangeOutcome.Protected, person);
        }

        if(Validate(command, person) is { } refusal) {
            return new AccessChange(refusal, person);
        }

        var wasWaiting = identity.Principal == null;
        await ExecuteAsync(command, identity, actor, cancellationToken);
        return new AccessChange(AccessChangeOutcome.Changed, ToPerson(identity), wasWaiting);
    }

    private AccessPerson ToPerson(ChatIdentity identity) {
        return AccessPerson.From(identity, _options.IsOwner(identity.Channel, identity.ExternalUserId));
    }

    private static AccessChangeOutcome? Validate(AccessCommand command, AccessPerson person) {
        return command.Operation switch {
            AccessOperation.SetRole or AccessOperation.Approve or AccessOperation.ChangeRole when !IsAssignable(command.Role) => AccessChangeOutcome.InvalidRole,
            AccessOperation.Approve when person.State != AccessStates.Pending => AccessChangeOutcome.InvalidState,
            AccessOperation.ChangeRole when person.State != AccessStates.Active => AccessChangeOutcome.InvalidState,
            AccessOperation.ChangeRole when person.Role == command.Role => AccessChangeOutcome.Unchanged,
            AccessOperation.Block when person.State == AccessStates.Blocked => AccessChangeOutcome.Unchanged,
            AccessOperation.Unblock when person.State != AccessStates.Blocked => AccessChangeOutcome.InvalidState,
            _ => null
        };
    }

    private static bool IsAssignable(string? role) {
        return role is ChatRoles.Reader or ChatRoles.Operator;
    }

    private static bool GrantsRole(AccessOperation operation) {
        return operation is AccessOperation.SetRole or AccessOperation.Approve or AccessOperation.ChangeRole;
    }

    private Task ExecuteAsync(AccessCommand command, ChatIdentity identity, AccessActor actor, CancellationToken cancellationToken) {
        return command.Operation switch {
            AccessOperation.Block => _identityManager.BlockAsync(identity, cancellationToken),
            AccessOperation.Unblock => _identityManager.UnblockAsync(identity, cancellationToken),
            _ => _identityManager.ApplyRoleAsync(identity, command.Role!, actor.Name, cancellationToken)
        };
    }

    private static string LocalChangeNotice(AccessOperation operation, AccessPerson person) {
        var name = AccessText.Name(person);
        return operation switch {
            AccessOperation.Block => $"🖥️ Desde el PC: {name} quedó bloqueado.",
            AccessOperation.Unblock => person.State == AccessStates.Active
                ? $"🖥️ Desde el PC: {name} quedó desbloqueado y vuelve como {AccessText.Role(person.Role)}."
                : $"🖥️ Desde el PC: {name} quedó desbloqueado y vuelve a estar pendiente.",
            _ => $"🖥️ Desde el PC: {name} ahora es {AccessText.Role(person.Role)}."
        };
    }

    private IChatOutboundClient? TelegramClient() {
        return _outboundClients.FirstOrDefault(c => c.Channel == ChatChannel.Telegram);
    }

    private async Task NotifyOwnersAsync(string text, CancellationToken cancellationToken) {
        if(TelegramClient() is not { } client) {
            return;
        }

        foreach(var owner in _options.TelegramOwnerIds()) {
            try {
                await client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = owner, Text = text }, cancellationToken);
            } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
                _logger.LogWarning("No pude avisarle al owner {Owner} del cambio de acceso hecho desde el PC: {Error}", owner, ex.Message);
            }
        }
    }

    private async Task WelcomeAsync(AccessPerson person, CancellationToken cancellationToken) {
        if(!string.Equals(person.Channel, ChatChannel.Telegram.ToString(), StringComparison.Ordinal) || TelegramClient() is not { } client) {
            return;
        }

        try {
            await client.SendTextAsync(new OutboundChatMessage {
                Channel = ChatChannel.Telegram,
                ConversationId = person.ExternalUserId,
                Text = "Ya tienes acceso al asistente. Escribe /ayuda para ver lo que puedo hacer."
            }, cancellationToken);
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning("No pude avisarle a {UserId} que ya tiene acceso: {Error}", person.ExternalUserId, ex.Message);
        }
    }
}
