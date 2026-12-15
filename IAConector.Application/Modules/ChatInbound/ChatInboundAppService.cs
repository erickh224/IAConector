using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatInbound;

internal sealed class ChatInboundAppService : IChatInboundAppService {

    private readonly IChatAccessAppService _accessService;
    private readonly IChatCommandManager _commandManager;
    private readonly IHerdrDelegationCoordinator _herdrDelegationCoordinator;
    private readonly IConversationScopeResolver _scopeResolver;
    private readonly IHerdrControllerSessionManager _controllerSessions;
    private readonly HerdrSessionsOptions _herdrOptions;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly IEnumerable<IChatReactions> _reactions;
    private readonly IEnumerable<IChatKeyboardPrompt> _keyboards;
    private readonly ISessionAttachmentInbox _sessionAttachments;
    private readonly IUnboundTopicManager _unboundTopics;
    private readonly UnboundTopicMemory _hints;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ChatInboundAppService> _logger;

    public ChatInboundAppService(
        IChatAccessAppService accessService,
        IChatCommandManager commandManager,
        IHerdrDelegationCoordinator herdrDelegationCoordinator,
        IConversationScopeResolver scopeResolver,
        IHerdrControllerSessionManager controllerSessions,
        IOptions<HerdrSessionsOptions> herdrOptions,
        ICurrentChatUser currentChatUser,
        IEnumerable<IChatOutboundClient> outboundClients,
        IEnumerable<IChatReactions> reactions,
        IEnumerable<IChatKeyboardPrompt> keyboards,
        ISessionAttachmentInbox sessionAttachments,
        IUnboundTopicManager unboundTopics,
        UnboundTopicMemory hints,
        TimeProvider timeProvider,
        ILogger<ChatInboundAppService> logger) {
        _accessService = accessService;
        _commandManager = commandManager;
        _herdrDelegationCoordinator = herdrDelegationCoordinator;
        _scopeResolver = scopeResolver;
        _controllerSessions = controllerSessions;
        _herdrOptions = herdrOptions.Value;
        _currentChatUser = currentChatUser;
        _outboundClients = outboundClients;
        _reactions = reactions;
        _keyboards = keyboards;
        _sessionAttachments = sessionAttachments;
        _unboundTopics = unboundTopics;
        _hints = hints;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<OutboundChatMessage?> HandleInboundAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        if(!message.IsBotMentioned) {
            return null;
        }

        var access = await _accessService.AuthorizeAsync(message, cancellationToken);
        if(!access.Allowed) {
            return await BuildAccessDeniedOutboundAsync(message, access, cancellationToken);
        }

        var command = await _commandManager.TryExecuteAsync(message, cancellationToken);
        if(command.Handled) {
            return command.Reply == null ? null : await SendCommandReplyAsync(message, command, cancellationToken);
        }

        if(await TryAnswerAgentQuestionAsync(message, cancellationToken) is { } answered) {
            return await SendSimpleReplyAsync(message, answered, cancellationToken);
        }

        var direct = await TryDeliverToSessionTopicAsync(message, cancellationToken);
        if(direct.Handled) {
            return direct.Reply == null ? null : await SendSimpleReplyAsync(message, direct.Reply, cancellationToken);
        }

        var controller = await TryDeliverToControllerAsync(message, cancellationToken);
        if(controller.Handled) {
            return controller.Reply == null ? null : await SendSimpleReplyAsync(message, controller.Reply, cancellationToken);
        }

        if(await _unboundTopics.TryHandleAsync(message, cancellationToken) is { } unbound) {
            return unbound.Reply == null ? null : await SendCommandReplyAsync(message, unbound, cancellationToken);
        }

        return await ReplyOutsideSessionAsync(message, cancellationToken);
    }

    private async Task<OutboundChatMessage?> ReplyOutsideSessionAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        var isOwner = _currentChatUser.IsAtLeast(ChatRoles.Owner);
        if(message.IsGroupConversation && !_hints.ShouldHint(message.ConversationId, isOwner, _timeProvider.GetUtcNow())) {
            return null;
        }

        _logger.LogInformation("Mensaje {MessageId} fuera de las sesiones: respondo cómo seguir.", message.MessageId);
        return await SendSimpleReplyAsync(message, OutsideSessionText.For(isOwner, _herdrOptions.Enabled), cancellationToken);
    }

    private async Task<(bool Handled, string? Reply)> TryDeliverToSessionTopicAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        if(!_herdrOptions.DirectTopicMessages || message.ThreadId == null || !HasContent(message) || !IsHerdrAvailable()) {
            return (false, null);
        }

        if(await _scopeResolver.ResolveAsync(message, cancellationToken) is not { } topic) {
            return (false, null);
        }

        if((topic.IsClosed || topic.Number == null) && _controllerSessions.FindForTopic(topic.TerminalId, topic.Name) is { } controller) {
            return await OpenControllerAndDeliverAsync(message, controller.Name, announce: controller.CanOpen, cancellationToken);
        }

        if(topic.IsClosed) {
            return (true, $"⚠️ La sesión «{topic.Name}» está cerrada: no le entregué tu mensaje. Escribe en el tema de otra sesión o abre una con /nuevo <carpeta>.");
        }

        if(topic.Number == null) {
            return (true, $"⚠️ No encuentro abierta la sesión «{topic.Name}» en herdr: no le entregué tu mensaje.");
        }

        return await DeliverToSessionAsync(message, topic.Selector, cancellationToken);
    }

    private async Task<(bool Handled, string? Reply)> TryDeliverToControllerAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        if(message.IsGroupConversation || message.ThreadId != null || !HasContent(message) || !IsHerdrAvailable()) {
            return (false, null);
        }

        if(await _controllerSessions.FindForPrivateChatAsync(cancellationToken) is not { } controller) {
            return (false, null);
        }

        if(controller.Session is { } session) {
            _logger.LogInformation("Mensaje {MessageId} del chat privado: va a la sesión controlador «{Name}».", message.MessageId, controller.Name);
            return await DeliverToSessionAsync(message, session.Key, cancellationToken);
        }

        if(!controller.CanOpen) {
            _logger.LogInformation("Mensaje {MessageId} del chat privado: la sesión controlador «{Name}» no está disponible.", message.MessageId, controller.Name);
            return (true, OutsideSessionText.ControllerUnavailable(controller.Name));
        }

        return await OpenControllerAndDeliverAsync(message, controller.Name, announce: true, cancellationToken);
    }

    private async Task<(bool Handled, string? Reply)> OpenControllerAndDeliverAsync(InboundChatMessage message, string name, bool announce, CancellationToken cancellationToken) {
        if(announce) {
            _logger.LogInformation("Mensaje {MessageId}: la sesión controlador «{Name}» no está abierta; la abro para entregárselo.", message.MessageId, name);
            await SendSimpleReplyAsync(message, $"⏳ Abriendo {name}…", cancellationToken);
        }

        var opening = await _controllerSessions.OpenAsync(cancellationToken);
        if(opening.Session is not { } session) {
            _logger.LogWarning("Mensaje {MessageId}: no pude abrir la sesión controlador «{Name}»: {Problem}", message.MessageId, name, opening.Problem);
            return (true, OutsideSessionText.ControllerNotOpened(name, opening.Problem));
        }

        return await DeliverToSessionAsync(message, session.Key, cancellationToken);
    }

    private async Task<(bool Handled, string? Reply)> DeliverToSessionAsync(InboundChatMessage message, string selector, CancellationToken cancellationToken) {
        if(message.Attachments.Count > 0) {
            return (true, await _sessionAttachments.AcceptAsync(message, selector, cancellationToken));
        }

        await _sessionAttachments.FlushPendingAsync(message.Channel, message.ConversationId, cancellationToken);
        try {
            var requester = new HerdrRequester(message.Channel, message.ConversationId, message.Sender.Id, message.MessageId);
            var prompt = SessionTopicPrompt.Build(message.Text ?? string.Empty, message.QuotedText);
            var ticket = await _herdrDelegationCoordinator.DelegateDirectAsync(selector, prompt, requester, cancellationToken);
            if(!ticket.Queued) {
                return await ReactAsync(message, ChatReactionEmojis.Seen, cancellationToken) ? (true, null) : (true, "📤 Enviado.");
            }

            if(await ReactAsync(message, ChatReactionEmojis.Queued, cancellationToken)) {
                return (true, null);
            }

            var reason = ticket.Session.Agent.Status.Equals("blocked", StringComparison.OrdinalIgnoreCase)
                ? "está esperando un permiso: respóndelo (/si, /no) y"
                : "está ocupada:";
            return (true, $"⏳ {ticket.Session.DisplayName} {reason} le envío tu mensaje apenas se libere.");
        } catch(InvalidOperationException ex) {
            return (true, $"⚠️ {ex.Message}");
        }
    }

    private async Task<string?> TryAnswerAgentQuestionAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        if(message.Attachments.Count > 0 || string.IsNullOrWhiteSpace(message.Text) || !IsHerdrAvailable()) {
            return null;
        }

        return await _herdrDelegationCoordinator.AnswerWithTextAsync(message.Channel, message.ConversationId, message.Sender.Id, message.Text, cancellationToken);
    }

    private async Task<bool> ReactAsync(InboundChatMessage message, string emoji, CancellationToken cancellationToken) {
        var reactions = _reactions.FirstOrDefault(r => r.Channel == message.Channel);
        return reactions != null && await reactions.ReactAsync(message.ConversationId, message.MessageId, emoji, cancellationToken);
    }

    private static bool HasContent(InboundChatMessage message) {
        return message.Attachments.Count > 0 || !string.IsNullOrWhiteSpace(message.Text);
    }

    private bool IsHerdrAvailable() {
        return _herdrOptions.Enabled && _currentChatUser.IsAtLeast(ChatRoles.Owner);
    }

    private Task<OutboundChatMessage?> BuildAccessDeniedOutboundAsync(InboundChatMessage message, ChatAccessDecision access, CancellationToken cancellationToken) {
        if(string.IsNullOrWhiteSpace(access.ReplyText)) {
            return Task.FromResult<OutboundChatMessage?>(null);
        }

        return SendSimpleReplyAsync(message, access.ReplyText, cancellationToken)!;
    }

    private async Task<OutboundChatMessage?> SendCommandReplyAsync(InboundChatMessage message, ChatCommandResult command, CancellationToken cancellationToken) {
        var keyboard = command.Keyboard != null
            ? _keyboards.FirstOrDefault(k => k.Channel == message.Channel)
            : null;
        if(keyboard == null) {
            return await SendSimpleReplyAsync(message, command.Reply!, cancellationToken);
        }

        try {
            await keyboard.SendKeyboardAsync(message.ConversationId, command.Reply!, command.Keyboard!, message.MessageId, cancellationToken);
            return new OutboundChatMessage { Channel = message.Channel, ConversationId = message.ConversationId, ReplyToMessageId = message.MessageId, Text = command.Reply! };
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogWarning(ex, "No se pudieron mandar los botones del comando; va solo el texto.");
            return await SendSimpleReplyAsync(message, command.Reply!, cancellationToken);
        }
    }

    private async Task<OutboundChatMessage?> SendSimpleReplyAsync(InboundChatMessage message, string text, CancellationToken cancellationToken) {
        var outbound = new OutboundChatMessage {
            Channel = message.Channel,
            ConversationId = message.ConversationId,
            ReplyToMessageId = message.MessageId,
            Text = text
        };

        var outboundClient = _outboundClients.FirstOrDefault(c => c.Channel == message.Channel);
        if(outboundClient != null) {
            try {
                await outboundClient.SendTextAsync(outbound, cancellationToken);
            } catch(Exception ex) {
                _logger.LogError(ex, "Failed to send reply on channel {Channel}", message.Channel);
            }
        }

        return outbound;
    }
}