using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.Identity;

/// <summary>
/// Control de acceso común a todos los canales. Un mensaje entrante pasa por acá antes
/// de llegar al modelo: identidad → estado → rol → conversación.
/// </summary>
internal class ChatAccessAppService : IChatAccessAppService {

    private static int _insecureModeWarned;

    private readonly IChatIdentityManager _identityManager;
    private readonly IAccessRequestNotifier _requestNotifier;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly ChatAccessOptions _options;
    private readonly TelegramForumOptions _forumOptions;
    private readonly ILogger<ChatAccessAppService> _logger;

    public ChatAccessAppService(
        IChatIdentityManager identityManager,
        IAccessRequestNotifier requestNotifier,
        ICurrentChatUser currentChatUser,
        IOptions<ChatAccessOptions> options,
        IOptions<TelegramForumOptions> forumOptions,
        ILogger<ChatAccessAppService> logger) {
        _identityManager = identityManager;
        _requestNotifier = requestNotifier;
        _currentChatUser = currentChatUser;
        _options = options.Value;
        _forumOptions = forumOptions.Value;
        _logger = logger;
    }

    public async Task<ChatAccessDecision> AuthorizeAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        var channel = message.Channel.ToString();
        var externalUserId = message.Sender?.Id ?? "unknown";
        var displayName = message.Sender?.DisplayName;
        var isForumChat = IsForumChat(message);

        // Antes que todo, incluso con el control desactivado: en el grupo de temas solo escriben el owner y
        // la lista blanca, y a un extraño no se le registra identidad ni se le contesta.
        if(isForumChat && !IsConfiguredOwner(channel, externalUserId) && !_forumOptions.ForumAllowedUserIds.Any(id => string.Equals(id?.Trim(), externalUserId, StringComparison.Ordinal))) {
            LogDenied(channel, externalUserId, displayName, message, ChatAccessOutcome.ConversationNotAllowed);
            return ChatAccessDecision.Deny(ChatAccessOutcome.ConversationNotAllowed, "Remitente fuera de la lista blanca del grupo de temas");
        }

        if(!_options.Enabled) {
            if(Interlocked.Exchange(ref _insecureModeWarned, 1) == 0) {
                _logger.LogWarning(
                    "ChatAccess:Enabled=false — el control de acceso está DESACTIVADO: cualquiera que encuentre el bot puede usarlo. Sólo para desarrollo local.");
            }
            PublishCurrentUser(message, channel, externalUserId, displayName, ChatRoles.Owner, null);
            return ChatAccessDecision.Allow(ChatRoles.Owner, null);
        }

        var identity = IsConfiguredOwner(channel, externalUserId)
            ? await _identityManager.EnsureOwnerAsync(channel, externalUserId, displayName, cancellationToken)
            : await _identityManager.FindIdentityAsync(channel, externalUserId, displayName, message.Sender?.Username, cancellationToken);

        var isNewRequest = false;
        if(identity == null) {
            var stranger = await AdmitStrangerAsync(message, channel, externalUserId, displayName, isForumChat, cancellationToken);
            if(stranger.Denied != null) {
                return stranger.Denied;
            }

            identity = stranger.Identity!;
            isNewRequest = true;
        }

        if(string.Equals(identity.Status, ChatIdentityStatus.Blocked, StringComparison.OrdinalIgnoreCase)) {
            await _identityManager.TrackAccessAsync(identity, false, ChatAccessOutcome.Blocked, cancellationToken);
            LogDenied(channel, externalUserId, displayName, message, ChatAccessOutcome.Blocked);
            return ChatAccessDecision.Deny(ChatAccessOutcome.Blocked, "Identidad bloqueada");
        }

        if(!string.Equals(identity.Status, ChatIdentityStatus.Active, StringComparison.OrdinalIgnoreCase) || identity.PrincipalId == null) {
            var utcNow = DateTime.UtcNow;
            var noticeDue = identity.PendingNoticeAt == null || utcNow - identity.PendingNoticeAt >= ChatIdentityLimits.PendingNoticeInterval;
            if(noticeDue) {
                identity.PendingNoticeAt = utcNow;
            }

            await _identityManager.TrackAccessAsync(identity, false, ChatAccessOutcome.Pending, cancellationToken);
            if(isNewRequest) {
                await _requestNotifier.NotifyOwnersAsync(identity, cancellationToken);
            }

            if(!noticeDue) {
                return ChatAccessDecision.Deny(ChatAccessOutcome.Pending, "Identidad pendiente de aprobación (ya se le avisó hoy)");
            }

            LogDenied(channel, externalUserId, displayName, message, ChatAccessOutcome.Pending);
            return ChatAccessDecision.Deny(ChatAccessOutcome.Pending, "Identidad pendiente de aprobación",
                _options.NotifyPending ? PendingReply() : null);
        }

        var principal = identity.Principal;
        if(principal == null || !string.Equals(principal.Status, ChatPrincipalStatus.Active, StringComparison.OrdinalIgnoreCase)) {
            await _identityManager.TrackAccessAsync(identity, false, ChatAccessOutcome.PrincipalBlocked, cancellationToken);
            LogDenied(channel, externalUserId, displayName, message, ChatAccessOutcome.PrincipalBlocked);
            return ChatAccessDecision.Deny(ChatAccessOutcome.PrincipalBlocked, "Principal inactivo o bloqueado");
        }

        var role = ChatRoles.Normalize(principal.Role);
        if(!ChatRoles.IsAtLeast(role, _options.MinimumRole)) {
            await _identityManager.TrackAccessAsync(identity, false, ChatAccessOutcome.InsufficientRole, cancellationToken);
            LogDenied(channel, externalUserId, displayName, message, ChatAccessOutcome.InsufficientRole);
            return ChatAccessDecision.Deny(ChatAccessOutcome.InsufficientRole,
                $"Rol '{role}' menor al mínimo '{_options.MinimumRole}'", UnauthorizedReply());
        }

        // En un grupo hay N personas: autorizar la conversación no autoriza a todas,
        // por eso se exigen las dos condiciones (conversación permitida Y remitente autorizado).
        if(message.IsGroupConversation && !isForumChat) {
            var conversation = await _identityManager.GetConversationAsync(channel, ContainerConversationId(message), cancellationToken);
            var conversationAllowed = conversation != null
                && string.Equals(conversation.Status, ChatConversationStatus.Allowed, StringComparison.OrdinalIgnoreCase);

            if(!conversationAllowed && !_options.AllowUnlistedGroups) {
                await _identityManager.TrackAccessAsync(identity, false, ChatAccessOutcome.ConversationNotAllowed, cancellationToken);
                LogDeniedConversation(channel, message);
                return ChatAccessDecision.Deny(ChatAccessOutcome.ConversationNotAllowed,
                    $"Conversación grupal no autorizada: {message.ConversationId}");
            }

            if(conversation?.MinimumRole != null && !ChatRoles.IsAtLeast(role, conversation.MinimumRole)) {
                await _identityManager.TrackAccessAsync(identity, false, ChatAccessOutcome.InsufficientRole, cancellationToken);
                LogDenied(channel, externalUserId, displayName, message, ChatAccessOutcome.InsufficientRole);
                return ChatAccessDecision.Deny(ChatAccessOutcome.InsufficientRole,
                    $"Rol '{role}' menor al mínimo '{conversation.MinimumRole}' de la conversación");
            }
        }

        await _identityManager.TrackAccessAsync(identity, true, ChatAccessOutcome.Allowed, cancellationToken);
        PublishCurrentUser(message, channel, externalUserId, identity.DisplayName ?? displayName, role, principal.Id);

        _logger.LogInformation("Acceso permitido: canal={Channel} usuario={UserId} rol={Role}", channel, externalUserId, role);
        return ChatAccessDecision.Allow(role, principal.Id);
    }

    public async Task BootstrapAsync(CancellationToken cancellationToken = default) {
        foreach(var owner in _options.Owners) {
            if(string.IsNullOrWhiteSpace(owner.Channel) || string.IsNullOrWhiteSpace(owner.ExternalUserId)) {
                _logger.LogWarning("ChatAccess:Owners tiene una entrada incompleta (Channel/ExternalUserId vacíos). Se ignora.");
                continue;
            }
            await _identityManager.EnsureOwnerAsync(owner.Channel.Trim(), owner.ExternalUserId.Trim(), owner.DisplayName, cancellationToken);
            _logger.LogInformation("Owner asegurado: canal={Channel} usuario={UserId}", owner.Channel, owner.ExternalUserId);
        }

        foreach(var conversation in _options.Conversations) {
            if(string.IsNullOrWhiteSpace(conversation.Channel) || string.IsNullOrWhiteSpace(conversation.ExternalConversationId)) {
                _logger.LogWarning("ChatAccess:Conversations tiene una entrada incompleta. Se ignora.");
                continue;
            }
            await _identityManager.UpsertConversationAsync(
                conversation.Channel.Trim(),
                conversation.ExternalConversationId.Trim(),
                conversation.Kind,
                conversation.Status,
                conversation.Title,
                conversation.MinimumRole,
                cancellationToken);
        }

        if(_options.Enabled && _options.Owners.Count == 0) {
            _logger.LogWarning(
                "ChatAccess está activo pero no hay owners configurados. Nadie podrá usar el bot hasta que agregues tu id " +
                "en ChatAccess:Owners. Escríbele al bot y copia el user_id que aparece en el log de acceso denegado.");
        }

        await LogPendingIdentitiesAsync(cancellationToken);
    }

    /// <summary>
    /// Un desconocido que escribe: se registra como pendiente una sola vez, salvo que el registro esté apagado, que escriba
    /// desde un grupo no autorizado o que ya haya demasiadas solicitudes esperando. En esos casos se lo ignora sin registrarlo.
    /// </summary>
    private async Task<(ChatIdentity? Identity, ChatAccessDecision? Denied)> AdmitStrangerAsync(InboundChatMessage message, string channel, string externalUserId, string? displayName, bool isForumChat, CancellationToken cancellationToken) {
        if(!_options.AutoRegisterUnknown) {
            LogDenied(channel, externalUserId, displayName, message, ChatAccessOutcome.Unknown);
            return (null, ChatAccessDecision.Deny(ChatAccessOutcome.Unknown, "Identidad desconocida y AutoRegisterUnknown=false",
                _options.NotifyUnauthorized ? UnauthorizedReply() : null));
        }

        if(message.IsGroupConversation && !isForumChat && !_options.AllowUnlistedGroups) {
            var conversation = await _identityManager.GetConversationAsync(channel, ContainerConversationId(message), cancellationToken);
            if(conversation == null || !string.Equals(conversation.Status, ChatConversationStatus.Allowed, StringComparison.OrdinalIgnoreCase)) {
                LogDeniedConversation(channel, message);
                return (null, ChatAccessDecision.Deny(ChatAccessOutcome.ConversationNotAllowed, $"Desconocido en una conversación grupal no autorizada: {message.ConversationId}"));
            }
        }

        if(await _identityManager.CountPendingAsync(cancellationToken) >= ChatIdentityLimits.MaxPending) {
            if(_requestNotifier.TryClaimPendingFullWarning()) {
                _logger.LogWarning(
                    "Ya hay {Max} solicitudes de acceso pendientes: los desconocidos nuevos se ignoran sin registrarlos hasta que apruebes o bloquees " +
                    "alguna con /acceso pendientes, o hasta que la retención borre las de más de {Days} días.",
                    ChatIdentityLimits.MaxPending, ChatIdentityLimits.PendingLifetime.Days);
            }

            return (null, ChatAccessDecision.Deny(ChatAccessOutcome.Unknown, "Cupo de solicitudes pendientes lleno"));
        }

        _requestNotifier.ResetPendingFullWarning();
        var identity = await _identityManager.RegisterPendingAsync(channel, externalUserId, displayName, message.Sender?.Username, cancellationToken);
        return (identity, null);
    }

    /// <summary>
    /// Lista al arrancar quién está esperando aprobación, para no depender de encontrar
    /// el warning del rechazo en el scroll de la consola.
    /// </summary>
    private async Task LogPendingIdentitiesAsync(CancellationToken cancellationToken) {
        var pending = await _identityManager.ListIdentitiesAsync(pendingOnly: true, ChatIdentityLimits.MaxPending, cancellationToken);
        if(pending.Count == 0) {
            return;
        }

        var detail = string.Join(" | ", pending.Select(x =>
            $"{x.Channel}/{x.ExternalUserId} ({x.DisplayName ?? "sin nombre"}, visto {x.LastSeenAt?.ToString("yyyy-MM-dd HH:mm") ?? "nunca"})"));

        _logger.LogWarning(
            "Identidades pendientes de aprobación ({Count}): {Identities}. " +
            "Apruébalas o bloquéalas con /acceso pendientes en tu chat privado con el bot.",
            pending.Count, detail);
    }

    /// <summary>El grupo de temas se autoriza por su chat_id configurado, no por la tabla de conversaciones.</summary>
    private bool IsForumChat(InboundChatMessage message) {
        return message.Channel == ChatChannel.Telegram && _forumOptions.IsForumChat(ContainerConversationId(message));
    }

    /// <summary>El acceso se decide por el chat, nunca por el tema: autorizar un grupo autoriza todos sus temas.</summary>
    private static string ContainerConversationId(InboundChatMessage message) {
        return message.ThreadId != null ? ChatAddress.Parse(message.ConversationId).ChatId : message.ConversationId;
    }

    private bool IsConfiguredOwner(string channel, string externalUserId) {
        return _options.IsOwner(channel, externalUserId);
    }

    private void PublishCurrentUser(InboundChatMessage message, string channel, string externalUserId, string? displayName, string role, Guid? principalId) {
        _currentChatUser.Set(new ChatUserContext {
            Channel = channel,
            ExternalUserId = externalUserId,
            DisplayName = displayName,
            PrincipalId = principalId,
            Role = role,
            ConversationId = message.ConversationId,
            IsGroupConversation = message.IsGroupConversation
        });
    }

    private void LogDenied(string channel, string externalUserId, string? displayName, InboundChatMessage message, string outcome) {
        _logger.LogWarning(
            "Acceso denegado ({Outcome}): canal={Channel} usuario={UserId} nombre={DisplayName} conversacion={ConversationId}. " +
            "Si es pendiente, apruébalo con /acceso pendientes en tu chat privado con el bot; si eres tú, agrégate a " +
            "ChatAccess:Owners → {{ \"channel\": \"{Channel}\", \"externalUserId\": \"{UserId}\" }}.",
            outcome, channel, externalUserId, displayName ?? "(sin nombre)", message.ConversationId, channel, externalUserId);
    }

    private void LogDeniedConversation(string channel, InboundChatMessage message) {
        _logger.LogWarning(
            "Acceso denegado (conversación grupal no autorizada): canal={Channel} conversacion={ConversationId}. " +
            "Para permitirla agrega a ChatAccess:Conversations → {{ \"channel\": \"{Channel}\", \"externalConversationId\": \"{ConversationId}\", \"status\": \"allowed\" }}.",
            channel, message.ConversationId, channel, message.ConversationId);
    }

    private static string PendingReply() {
        return "Tu solicitud de acceso quedó registrada y está pendiente de aprobación.";
    }

    private static string UnauthorizedReply() {
        return "No tienes acceso habilitado a este asistente.";
    }
}
