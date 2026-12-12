using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.Identity;

internal class AccessAdminManager : IAccessAdminManager {

    public const int MaxListed = 20;

    public const int MaxAckLength = 200;

    private readonly IAccessAdministrationManager _administration;
    private readonly AccessButtons _buttons;
    private readonly ICurrentChatUser _currentChatUser;

    public AccessAdminManager(IAccessAdministrationManager administration, AccessButtons buttons, ICurrentChatUser currentChatUser) {
        _administration = administration;
        _buttons = buttons;
        _currentChatUser = currentChatUser;
    }

    public async Task<ChatCommandResult> ExecuteAsync(string arguments, InboundChatMessage message, CancellationToken cancellationToken = default) {
        if(!_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return ChatCommandResult.Text("Solo un owner puede administrar el acceso.");
        }

        if(message.IsGroupConversation) {
            return ChatCommandResult.Text("Usa /acceso en tu chat privado con el bot: aquí lo verían todos.");
        }

        var filter = arguments.Trim().ToLowerInvariant();
        if(filter is not ("" or "pendientes" or "pendiente")) {
            return ChatCommandResult.Text("Uso: /acceso para ver a todos, o /acceso pendientes para las solicitudes sin aprobar.");
        }

        var pendingOnly = filter.Length > 0;
        var people = await _administration.ListAsync(pendingOnly, MaxListed, cancellationToken);
        if(people.Count == 0) {
            return ChatCommandResult.Text(pendingOnly ? "No hay solicitudes pendientes." : "Todavía no hay nadie registrado.");
        }

        var actor = ActorFor(message);
        var lines = new List<string> { pendingOnly ? "Solicitudes pendientes:" : "Personas registradas:" };
        var rows = new List<IReadOnlyList<ChatButton>>();
        for(var i = 0; i < people.Count; i++) {
            var number = i + 1;
            var person = people[i];
            lines.Add($"{number}. {AccessText.Summary(person)}");
            if(!_administration.IsProtected(person, actor)) {
                rows.Add(_buttons.For(person, message.Sender.Id, number));
            }
        }

        if(people.Count == MaxListed) {
            lines.Add($"(Solo las {MaxListed} vistas más recientemente.)");
        }

        if(rows.Count == 0) {
            return ChatCommandResult.Text(string.Join("\n", lines));
        }

        lines.Add("");
        lines.Add("Los botones llevan el número de la persona. Si bloqueas a alguien, el bot lo ignora sin avisarle.");
        return ChatCommandResult.WithButtons(string.Join("\n", lines), rows);
    }

    public async Task<ChatButtonOutcome> HandleButtonAsync(InboundChatMessage presser, string callbackData, CancellationToken cancellationToken = default) {
        var action = _buttons.Find(callbackData);
        if(action == null) {
            return new ChatButtonOutcome("Este botón venció. Usa /acceso para ver el estado actual.", null);
        }

        if(!string.Equals(action.OwnerUserId, presser.Sender.Id, StringComparison.Ordinal) || !_currentChatUser.IsAtLeast(ChatRoles.Owner)) {
            return new ChatButtonOutcome("Este botón no es para ti.", null);
        }

        var command = action.Choice == AccessButtons.Block
            ? new AccessCommand(action.IdentityId, AccessOperation.Block, ExpectedVersion: action.Version)
            : new AccessCommand(action.IdentityId, AccessOperation.SetRole, action.Choice == AccessButtons.Operator ? ChatRoles.Operator : ChatRoles.Reader, action.Version);
        var change = await _administration.ApplyAsync(command, ActorFor(presser), cancellationToken);
        switch(change.Outcome) {
            case AccessChangeOutcome.NotFound:
                _buttons.Forget(callbackData);
                return Outcome(action, "Esa solicitud ya no existe.", "Esa solicitud ya no existe: la borró la retención o se resolvió de otra forma.");
            case AccessChangeOutcome.Stale or AccessChangeOutcome.Unchanged:
                _buttons.Forget(callbackData);
                return Outcome(action, "Esto ya cambió.", $"Esto ya cambió: {AccessText.Summary(change.Person!)}. Usa /acceso para decidir de nuevo.");
            case AccessChangeOutcome.Changed:
                _buttons.Forget(callbackData);
                return action.Choice == AccessButtons.Block
                    ? Outcome(action, "Bloqueado.", $"🚫 {AccessText.Name(change.Person!)} quedó bloqueado: el bot lo ignora sin avisarle.")
                    : Outcome(action, "Listo.", $"✅ {AccessText.Name(change.Person!)} ahora es {AccessText.Role(change.Person!.Role)}.");
            default:
                return new ChatButtonOutcome("No puedes cambiar tu acceso ni el de otro owner.", null);
        }
    }

    private AccessActor ActorFor(InboundChatMessage message) {
        return AccessActor.ChatOwner(message.Channel.ToString(), message.Sender.Id, _currentChatUser.PrincipalId);
    }

    private static ChatButtonOutcome Outcome(AccessButtonAction action, string ack, string result) {
        if(!action.InList) {
            return new ChatButtonOutcome(ack, result);
        }

        return new ChatButtonOutcome(result.Length <= MaxAckLength ? result : result[..(MaxAckLength - 1)] + "…", null);
    }
}
