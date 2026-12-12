using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.Identity;

internal class AccessAdminManager : IAccessAdminManager {

    public const int MaxListed = 20;

    /// <summary>Lo más largo que Telegram muestra en el aviso de un botón apretado.</summary>
    public const int MaxAckLength = 200;

    private readonly IChatIdentityManager _identityManager;
    private readonly AccessButtons _buttons;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly ChatAccessOptions _options;
    private readonly ILogger<AccessAdminManager> _logger;

    public AccessAdminManager(IChatIdentityManager identityManager, AccessButtons buttons, ICurrentChatUser currentChatUser, IEnumerable<IChatOutboundClient> outboundClients, IOptions<ChatAccessOptions> options, ILogger<AccessAdminManager> logger) {
        _identityManager = identityManager;
        _buttons = buttons;
        _currentChatUser = currentChatUser;
        _outboundClients = outboundClients;
        _options = options.Value;
        _logger = logger;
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
        var people = await _identityManager.ListIdentitiesAsync(pendingOnly, MaxListed, cancellationToken);
        if(people.Count == 0) {
            return ChatCommandResult.Text(pendingOnly ? "No hay solicitudes pendientes." : "Todavía no hay nadie registrado.");
        }

        var lines = new List<string> { pendingOnly ? "Solicitudes pendientes:" : "Personas registradas:" };
        var rows = new List<IReadOnlyList<ChatButton>>();
        for(var i = 0; i < people.Count; i++) {
            var number = i + 1;
            var person = people[i];
            lines.Add($"{number}. {AccessText.Summary(person)}");
            if(!IsProtected(person, message)) {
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

        var person = await _identityManager.GetIdentityAsync(action.IdentityId, cancellationToken);
        if(person == null) {
            _buttons.Forget(callbackData);
            return Outcome(action, "Esa solicitud ya no existe.", "Esa solicitud ya no existe: la borró la retención o se resolvió de otra forma.");
        }

        if(AccessButtons.VersionOf(person) != action.Version) {
            _buttons.Forget(callbackData);
            return Outcome(action, "Esto ya cambió.", $"Esto ya cambió: {AccessText.Summary(person)}. Usa /acceso para decidir de nuevo.");
        }

        if(IsProtected(person, presser)) {
            return new ChatButtonOutcome("No puedes cambiar tu acceso ni el de otro owner.", null);
        }

        var wasWaiting = person.Principal == null;
        if(action.Choice == AccessButtons.Block) {
            await _identityManager.BlockAsync(person, cancellationToken);
        } else {
            await _identityManager.ApplyRoleAsync(person, action.Choice == AccessButtons.Operator ? ChatRoles.Operator : ChatRoles.Reader, presser.Sender.Id, cancellationToken);
        }

        _buttons.Forget(callbackData);
        _logger.LogInformation("Acceso cambiado por {Owner}: {Channel}/{UserId} → {Choice}.", presser.Sender.Id, person.Channel, person.ExternalUserId, action.Choice);

        if(action.Choice == AccessButtons.Block) {
            return Outcome(action, "Bloqueado.", $"🚫 {AccessText.Name(person)} quedó bloqueado: el bot lo ignora sin avisarle.");
        }

        if(wasWaiting) {
            await WelcomeAsync(person, cancellationToken);
        }

        return Outcome(action, "Listo.", $"✅ {AccessText.Name(person)} ahora es {AccessText.Role(person)}.");
    }

    /// <summary>
    /// El aviso de una solicitud trata de una sola persona: su texto pasa a ser el resultado. La lista de /acceso trae a
    /// varias, así que queda como está para seguir decidiendo y el resultado va solo en el aviso del botón.
    /// </summary>
    private static ChatButtonOutcome Outcome(AccessButtonAction action, string ack, string result) {
        if(!action.InList) {
            return new ChatButtonOutcome(ack, result);
        }

        return new ChatButtonOutcome(result.Length <= MaxAckLength ? result : result[..(MaxAckLength - 1)] + "…", null);
    }

    /// <summary>Un owner no se cambia a sí mismo ni a otro owner: los owners salen de ChatAccess:Owners.</summary>
    private bool IsProtected(ChatIdentity person, InboundChatMessage presser) {
        var isSelf = (string.Equals(person.Channel, presser.Channel.ToString(), StringComparison.OrdinalIgnoreCase) && person.ExternalUserId == presser.Sender.Id)
            || (person.PrincipalId != null && person.PrincipalId == _currentChatUser.PrincipalId);
        return isSelf || person.Principal?.Role == ChatRoles.Owner || _options.IsOwner(person.Channel, person.ExternalUserId);
    }

    /// <summary>En Telegram el chat privado tiene el id del usuario: se le avisa que ya puede usar el bot.</summary>
    private async Task WelcomeAsync(ChatIdentity person, CancellationToken cancellationToken) {
        if(!string.Equals(person.Channel, ChatChannel.Telegram.ToString(), StringComparison.Ordinal)
            || _outboundClients.FirstOrDefault(c => c.Channel == ChatChannel.Telegram) is not { } client) {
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
