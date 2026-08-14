using IAConector.Application.Modules.AgentSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Options;
using Maxxa.Shared.Abstractions.Ai;
using Maxxa.Shared.Abstractions.Chat;
using Maxxa.Shared.Abstractions.Chat.Models;
using Maxxa.Shared.Abstractions.Documents;
using Maxxa.Shared.Abstractions.Knowledge;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatAssistant;

internal class ChatAssistantAppService : IChatAssistantAppService {

    private readonly IChatAssistantManager _manager;
    private readonly IChatAccessAppService _accessService;
    private readonly IAgentSessionManager _sessionManager;
    private readonly IChatCommandManager _commandManager;
    private readonly IClaudeClient _claudeClient;
    private readonly IDocumentTextExtractor _documentTextExtractor;
    private readonly ILocalKnowledgeStore _localKnowledgeStore;
    private readonly IAgentPlaybookLoader _agentPlaybookLoader;
    private readonly IEnumerable<IChatMediaDownloader> _mediaDownloaders;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly IEnumerable<IChatTypingIndicator> _typingIndicators;
    private readonly ChatAssistantOptions _options;
    private readonly ILogger<ChatAssistantAppService> _logger;

    public ChatAssistantAppService(
        IChatAssistantManager manager,
        IChatAccessAppService accessService,
        IAgentSessionManager sessionManager,
        IChatCommandManager commandManager,
        IClaudeClient claudeClient,
        IDocumentTextExtractor documentTextExtractor,
        ILocalKnowledgeStore localKnowledgeStore,
        IAgentPlaybookLoader agentPlaybookLoader,
        IEnumerable<IChatMediaDownloader> mediaDownloaders,
        IEnumerable<IChatOutboundClient> outboundClients,
        IEnumerable<IChatTypingIndicator> typingIndicators,
        IOptions<ChatAssistantOptions> options,
        ILogger<ChatAssistantAppService> logger) {
        _manager = manager;
        _accessService = accessService;
        _sessionManager = sessionManager;
        _commandManager = commandManager;
        _claudeClient = claudeClient;
        _documentTextExtractor = documentTextExtractor;
        _localKnowledgeStore = localKnowledgeStore;
        _agentPlaybookLoader = agentPlaybookLoader;
        _mediaDownloaders = mediaDownloaders;
        _outboundClients = outboundClients;
        _typingIndicators = typingIndicators;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<OutboundChatMessage?> HandleInboundAsync(InboundChatMessage message, CancellationToken cancellationToken = default) {
        // Orden deliberado: primero el trigger (barato, sin base) y después el control de acceso.
        // Al revés, cada mensaje suelto de un grupo crearía identidades y ruido de auditoría.
        if(!_manager.ShouldProcess(message)) {
            return null;
        }

        var access = await _accessService.AuthorizeAsync(message, cancellationToken);
        if(!access.Allowed) {
            await _manager.RecordDeniedAccessAsync(message, access, cancellationToken);
            return await BuildAccessDeniedOutboundAsync(message, access, cancellationToken);
        }

        // Los comandos se resuelven sin llamar al modelo: no gastan tokens ni ensucian el historial.
        if(_commandManager.IsCommand(message.Text)) {
            var commandReply = await _commandManager.ExecuteAsync(message, cancellationToken);
            return await SendSimpleReplyAsync(message, commandReply, cancellationToken);
        }

        var interactionId = await _manager.CreateInteractionRecordAsync(message, access, cancellationToken);

        // "Escribiendo…" mientras dura el procesamiento (adjuntos + llamada al modelo), para que
        // el silencio de varios segundos no se sienta como que el bot no recibió el mensaje.
        using var typingCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var typingTask = MaintainTypingIndicatorAsync(message, typingCts.Token);

        try {
            var contentParts = new List<ClaudeContentPart>();
            var userPrompt = BuildUserPrompt(message);
            contentParts.Add(new ClaudeContentPart { Text = userPrompt });

            string? attachmentMime = null;
            int? extractedTextLength = null;

            if(message.Attachments.Count > 0) {
                var downloader = _mediaDownloaders.FirstOrDefault(d => d.Channel == message.Channel)
                    ?? throw new InvalidOperationException($"No media downloader registered for channel {message.Channel}.");

                foreach(var attachment in message.Attachments) {
                    if(attachment.SizeBytes.HasValue && attachment.SizeBytes.Value > _options.MaxAttachmentSizeBytes) {
                        throw new InvalidOperationException($"El adjunto supera el tamaño máximo permitido ({_options.MaxAttachmentSizeBytes / (1024 * 1024)} MB).");
                    }

                    var media = await downloader.DownloadAsync(attachment, cancellationToken);
                    attachmentMime = media.MimeType;

                    if(media.SizeBytes > _options.MaxAttachmentSizeBytes) {
                        throw new InvalidOperationException($"El adjunto supera el tamaño máximo permitido ({_options.MaxAttachmentSizeBytes / (1024 * 1024)} MB).");
                    }

                    var extracted = await _documentTextExtractor.ExtractAsync(media.Content, media.MimeType, media.FileName, cancellationToken);

                    if(extracted.HasExtractableText && !string.IsNullOrWhiteSpace(extracted.Text)) {
                        var text = extracted.Text;
                        if(text.Length > _options.MaxExtractedTextChars) {
                            text = text[.._options.MaxExtractedTextChars] + "\n\n[... contenido truncado ...]";
                        }

                        extractedTextLength = text.Length;
                        contentParts.Add(new ClaudeContentPart {
                            Text = $"Contenido extraído del archivo '{media.FileName ?? attachment.FileName ?? "adjunto"}':\n\n{text}"
                        });
                    } else if(extracted.RawContent is { Length: > 0 } && IsVisionSupportedMime(extracted.MimeType)) {
                        contentParts.Add(new ClaudeContentPart {
                            MediaBytes = extracted.RawContent,
                            MediaMimeType = extracted.MimeType
                        });
                    } else {
                        contentParts.Add(new ClaudeContentPart {
                            Text = $"No se pudo extraer texto del archivo '{media.FileName ?? attachment.FileName ?? "adjunto"}' ({extracted.MimeType})."
                        });
                    }
                }
            }

            // El historial previo va primero y el turno actual al final: la API es stateless,
            // así que la memoria de la conversación se reconstruye en cada request.
            var session = await _sessionManager.GetOrCreateActiveAsync(
                message.Channel.ToString(), message.ConversationId, access.PrincipalId, _options.Model, cancellationToken);

            var messages = await _sessionManager.GetHistoryAsync(session.Id, _options.HistoryMaxMessages, cancellationToken);
            messages.Add(new ClaudeMessage { Role = ClaudeRoles.User, Content = contentParts });

            // Se persiste el turno del usuario antes de llamar al modelo: si la llamada falla,
            // igual queda registro de qué se pidió.
            await _sessionManager.AppendUserMessageAsync(session, userPrompt, cancellationToken);

            var request = new ClaudeRequest {
                SystemPrompt = await BuildSystemPromptAsync(cancellationToken),
                Messages = messages,
                MaxTokens = _options.MaxTokens,
                Effort = _options.Effort,
                Model = _options.Model
            };

            var pendingSends = new List<PendingLocalDocumentSend>();
            ClaudeResponse claudeResponse;
            if(_localKnowledgeStore.IsEnabled) {
                claudeResponse = await _claudeClient.CompleteWithToolsAsync(
                    request,
                    LocalKnowledgeClaudeTools.All,
                    (call, ct) => LocalKnowledgeClaudeTools.ExecuteAsync(_localKnowledgeStore, call, pendingSends, ct),
                    _localKnowledgeStore.MaxToolRounds,
                    cancellationToken);
            } else {
                claudeResponse = await _claudeClient.CompleteAsync(request, cancellationToken);
            }

            // Ya tenemos la respuesta: lo que queda es persistencia rápida, no hace falta seguir mostrando "escribiendo…".
            await StopTypingIndicatorAsync(typingCts, typingTask);

            await _sessionManager.AppendAssistantMessageAsync(session, claudeResponse, cancellationToken);

            var responseText = claudeResponse.Text;
            if(string.IsNullOrWhiteSpace(responseText) && pendingSends.Count > 0) {
                responseText = pendingSends.Count == 1
                    ? $"Te envío el archivo `{pendingSends[0].File.FileName}`."
                    : $"Te envío {pendingSends.Count} archivos adjuntos.";
            }

            if(claudeResponse.IsRefusal) {
                _logger.LogWarning("Claude rechazó la solicitud. Categoría: {Category}", claudeResponse.RefusalCategory ?? "(sin categoría)");
                responseText = "No puedo ayudarte con eso.";
            } else if(claudeResponse.ToolRoundsExhausted) {
                responseText = string.IsNullOrWhiteSpace(responseText)
                    ? "Me quedé sin rondas de herramientas antes de terminar. Probá acotando el pedido."
                    : responseText + "\n\n_(Corté por límite de rondas de herramientas; puede faltar información.)_";
            } else if(claudeResponse.IsTruncated) {
                responseText += "\n\n_(Respuesta cortada por límite de tokens.)_";
            }

            if(responseText.Length > _options.MaxResponseChars) {
                responseText = responseText[.._options.MaxResponseChars] + "\n\n[... respuesta truncada ...]";
            }

            var outbound = new OutboundChatMessage {
                Channel = message.Channel,
                ConversationId = message.ConversationId,
                ReplyToMessageId = message.MessageId,
                Text = responseText
            };

            await _manager.MarkCompletedAsync(
                interactionId,
                responseText,
                claudeResponse.Model,
                claudeResponse.InputTokens,
                claudeResponse.OutputTokens,
                extractedTextLength,
                attachmentMime,
                cancellationToken);

            if(ShouldSendViaOutboundClient(message.Channel)) {
                var outboundClient = _outboundClients.FirstOrDefault(c => c.Channel == message.Channel);
                if(outboundClient != null) {
                    await outboundClient.SendTextAsync(outbound, cancellationToken);
                    await SendPendingDocumentsAsync(outboundClient, message, pendingSends, cancellationToken);
                }
            }

            return outbound;
        } catch(Exception ex) {
            // Cubre el camino de error: si la excepción salta antes de llamar al modelo (p. ej. en la
            // descarga de un adjunto), el indicador todavía puede estar corriendo.
            await StopTypingIndicatorAsync(typingCts, typingTask);

            _logger.LogError(ex, "Error processing chat message {MessageId} on channel {Channel}", message.MessageId, message.Channel);
            await _manager.MarkFailedAsync(interactionId, ex.Message, cancellationToken);

            var errorOutbound = new OutboundChatMessage {
                Channel = message.Channel,
                ConversationId = message.ConversationId,
                ReplyToMessageId = message.MessageId,
                Text = "Ocurrió un error al procesar tu solicitud. Intenta nuevamente más tarde."
            };

            if(ShouldSendViaOutboundClient(message.Channel)) {
                var outboundClient = _outboundClients.FirstOrDefault(c => c.Channel == message.Channel);
                if(outboundClient != null) {
                    try {
                        await outboundClient.SendTextAsync(errorOutbound, cancellationToken);
                    } catch(Exception sendEx) {
                        _logger.LogError(sendEx, "Failed to send error message to channel {Channel}", message.Channel);
                    }
                }
            }

            return errorOutbound;
        }
    }

    private static readonly TimeSpan _typingRefreshInterval = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Repite el aviso de "escribiendo…" hasta que se cancele el token. Telegram lo expira a los
    /// ~5s, por eso se refresca cada 4. Si el canal no tiene indicador registrado, no hace nada.
    /// </summary>
    private async Task MaintainTypingIndicatorAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        var indicator = _typingIndicators.FirstOrDefault(x => x.Channel == message.Channel);
        if(indicator == null) {
            return;
        }

        try {
            while(!cancellationToken.IsCancellationRequested) {
                await indicator.SendTypingAsync(message.ConversationId, cancellationToken);
                await Task.Delay(_typingRefreshInterval, cancellationToken);
            }
        } catch(OperationCanceledException) {
            // Esperado: se cancela apenas hay respuesta para mostrar.
        } catch(Exception ex) {
            _logger.LogWarning(ex, "No se pudo mantener el indicador de escritura en el canal {Channel}", message.Channel);
        }
    }

    /// <summary>Cancela el loop de "escribiendo…" y espera a que termine, sin propagar la cancelación esperada.</summary>
    private static async Task StopTypingIndicatorAsync(CancellationTokenSource typingCts, Task typingTask) {
        if(typingCts.IsCancellationRequested) {
            return;
        }

        typingCts.Cancel();
        try {
            await typingTask;
        } catch(OperationCanceledException) {
            // Esperado.
        }
    }

    private Task<OutboundChatMessage?> BuildAccessDeniedOutboundAsync(
        InboundChatMessage message,
        ChatAccessDecision access,
        CancellationToken cancellationToken) {
        if(string.IsNullOrWhiteSpace(access.ReplyText)) {
            return Task.FromResult<OutboundChatMessage?>(null);
        }

        return SendSimpleReplyAsync(message, access.ReplyText, cancellationToken)!;
    }

    /// <summary>Responde algo que no vino del modelo (comandos, rechazos) por el canal correspondiente.</summary>
    private async Task<OutboundChatMessage?> SendSimpleReplyAsync(InboundChatMessage message, string text, CancellationToken cancellationToken) {
        var outbound = new OutboundChatMessage {
            Channel = message.Channel,
            ConversationId = message.ConversationId,
            ReplyToMessageId = message.MessageId,
            Text = text
        };

        if(ShouldSendViaOutboundClient(message.Channel)) {
            var outboundClient = _outboundClients.FirstOrDefault(c => c.Channel == message.Channel);
            if(outboundClient != null) {
                try {
                    await outboundClient.SendTextAsync(outbound, cancellationToken);
                } catch(Exception ex) {
                    _logger.LogError(ex, "Failed to send reply on channel {Channel}", message.Channel);
                }
            }
        }

        return outbound;
    }

    private async Task SendPendingDocumentsAsync(
        IChatOutboundClient outboundClient,
        InboundChatMessage message,
        IReadOnlyList<PendingLocalDocumentSend> pendingSends,
        CancellationToken cancellationToken) {
        foreach(var pending in pendingSends) {
            try {
                await outboundClient.SendDocumentAsync(new OutboundChatDocument {
                    Channel = message.Channel,
                    ConversationId = message.ConversationId,
                    ReplyToMessageId = message.MessageId,
                    FileName = pending.File.FileName,
                    Caption = pending.Caption,
                    Content = pending.File.Content,
                    MimeType = pending.File.MimeType
                }, cancellationToken);
            } catch(Exception ex) {
                _logger.LogError(ex, "Failed to send document {FileName} on channel {Channel}", pending.File.FileName, message.Channel);
                try {
                    await outboundClient.SendTextAsync(new OutboundChatMessage {
                        Channel = message.Channel,
                        ConversationId = message.ConversationId,
                        ReplyToMessageId = message.MessageId,
                        Text = $"No pude enviar el archivo `{pending.File.FileName}`: {ex.Message}"
                    }, cancellationToken);
                } catch(Exception sendEx) {
                    _logger.LogError(sendEx, "Failed to notify document send error on channel {Channel}", message.Channel);
                }
            }
        }
    }

    private async Task<string> BuildSystemPromptAsync(CancellationToken cancellationToken) {
        if(!_localKnowledgeStore.IsEnabled) {
            return _options.SystemPrompt;
        }

        var prompt = _options.SystemPrompt +
            " Tienes acceso a un sandbox local llamado IA-test con documentos del usuario. " +
            "Cuando te pidan listar, buscar, leer o analizar documentos de esa carpeta, usa las herramientas " +
            "list_local_documents, search_local_documents y read_local_document. " +
            "Cuando el usuario pida el archivo, descargarlo, mandárselo o adjuntarlo, usa send_local_document. " +
            "Cita la ruta relativa del archivo cuando bases la respuesta en un documento. " +
            "No inventes contenido de archivos que no hayas leído con las herramientas. " +
            "Antes de responder, respeta el guion operativo inyectado más abajo (rol, accesos, límites y tono).";

        var playbook = await _agentPlaybookLoader.LoadSystemInstructionsAsync(cancellationToken);
        if(string.IsNullOrWhiteSpace(playbook)) {
            return prompt;
        }

        return prompt + "\n\n# Guion operativo (fuente: IA-test/_guion)\n" + playbook;
    }

    private static string BuildUserPrompt(InboundChatMessage message) {
        if(!string.IsNullOrWhiteSpace(message.Text)) {
            return message.Text;
        }

        return message.Attachments.Count > 0
            ? "Analiza el archivo adjunto y responde según su contenido."
            : "Hola";
    }

    private static bool IsVisionSupportedMime(string mimeType) {
        return mimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || mimeType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ShouldSendViaOutboundClient(ChatChannel channel) {
        return channel is ChatChannel.WhatsApp or ChatChannel.Telegram;
    }
}
