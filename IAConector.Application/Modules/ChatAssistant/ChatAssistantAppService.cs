using System.Text.Json;
using IAConector.Application.Modules.AgentMode;
using IAConector.Application.Modules.AgentSessions;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.Identity;
using IAConector.Application.Modules.Mcp;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Modules.ToolAudit;
using IAConector.Application.Modules.ToolAudit.Dtos;
using IAConector.Application.Modules.ToolPolicy;
using IAConector.Application.Modules.Workspaces;
using IAConector.Application.Modules.Workspaces.Dtos;
using IAConector.Application.Options;
using IAConector.Application.Services.Agents;
using IAConector.Application.Services.Approvals;
using IAConector.Domain.Services.Security;
using IAConector.Domain.Tools;
using IAConector.Abstractions.Agents;
using IAConector.Abstractions.Ai;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Documents;
using IAConector.Abstractions.Knowledge;
using IAConector.Abstractions.Mcp;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.ChatAssistant;

internal class ChatAssistantAppService : IChatAssistantAppService {

    private const string RunAgentTaskToolName = "run_agent_task";

    private readonly IChatAssistantManager _manager;
    private readonly IChatAccessAppService _accessService;
    private readonly IAgentSessionManager _sessionManager;
    private readonly IChatCommandManager _commandManager;
    private readonly IMcpServerManager _mcpServerManager;
    private readonly IClaudeClient _claudeClient;
    private readonly IDocumentTextExtractor _documentTextExtractor;
    private readonly ILocalKnowledgeStore _localKnowledgeStore;
    private readonly IAgentPlaybookLoader _agentPlaybookLoader;
    private readonly IMcpLocalToolProvider _mcpLocalToolProvider;
    private readonly IToolPolicyManager _toolPolicyManager;
    private readonly IApprovalGate _approvalGate;
    private readonly ILocalAgentRunner _localAgentRunner;
    private readonly IWorkspaceCatalogManager _workspaceCatalogManager;
    private readonly IAgentTaskSessionTracker _agentTaskSessionTracker;
    private readonly IToolAuditManager _toolAuditManager;
    private readonly IAgentModeManager _agentModeManager;
    private readonly AgentModeOptions _agentModeOptions;
    private readonly IHerdrSessionManager _herdrSessionManager;
    private readonly IHerdrDelegationCoordinator _herdrDelegationCoordinator;
    private readonly IConversationScopeResolver _scopeResolver;
    private readonly HerdrSessionsOptions _herdrOptions;
    private readonly ICurrentChatUser _currentChatUser;
    private readonly IEnumerable<IChatMediaDownloader> _mediaDownloaders;
    private readonly IEnumerable<IChatOutboundClient> _outboundClients;
    private readonly IEnumerable<IChatTypingIndicator> _typingIndicators;
    private readonly IEnumerable<IChatProgressReporter> _progressReporters;
    private readonly IEnumerable<IChatReactions> _reactions;
    private readonly IEnumerable<IChatKeyboardPrompt> _keyboards;
    private readonly ISessionAttachmentInbox _sessionAttachments;
    private readonly ChatAssistantOptions _options;
    private readonly ILogger<ChatAssistantAppService> _logger;

    public ChatAssistantAppService(
        IChatAssistantManager manager,
        IChatAccessAppService accessService,
        IAgentSessionManager sessionManager,
        IChatCommandManager commandManager,
        IMcpServerManager mcpServerManager,
        IClaudeClient claudeClient,
        IDocumentTextExtractor documentTextExtractor,
        ILocalKnowledgeStore localKnowledgeStore,
        IAgentPlaybookLoader agentPlaybookLoader,
        IMcpLocalToolProvider mcpLocalToolProvider,
        IToolPolicyManager toolPolicyManager,
        IApprovalGate approvalGate,
        ILocalAgentRunner localAgentRunner,
        IWorkspaceCatalogManager workspaceCatalogManager,
        IAgentTaskSessionTracker agentTaskSessionTracker,
        IToolAuditManager toolAuditManager,
        IAgentModeManager agentModeManager,
        IOptions<AgentModeOptions> agentModeOptions,
        IHerdrSessionManager herdrSessionManager,
        IHerdrDelegationCoordinator herdrDelegationCoordinator,
        IConversationScopeResolver scopeResolver,
        IOptions<HerdrSessionsOptions> herdrOptions,
        ICurrentChatUser currentChatUser,
        IEnumerable<IChatMediaDownloader> mediaDownloaders,
        IEnumerable<IChatOutboundClient> outboundClients,
        IEnumerable<IChatTypingIndicator> typingIndicators,
        IEnumerable<IChatProgressReporter> progressReporters,
        IEnumerable<IChatReactions> reactions,
        IEnumerable<IChatKeyboardPrompt> keyboards,
        ISessionAttachmentInbox sessionAttachments,
        IOptions<ChatAssistantOptions> options,
        ILogger<ChatAssistantAppService> logger) {
        _manager = manager;
        _accessService = accessService;
        _sessionManager = sessionManager;
        _commandManager = commandManager;
        _mcpServerManager = mcpServerManager;
        _claudeClient = claudeClient;
        _documentTextExtractor = documentTextExtractor;
        _localKnowledgeStore = localKnowledgeStore;
        _agentPlaybookLoader = agentPlaybookLoader;
        _mcpLocalToolProvider = mcpLocalToolProvider;
        _toolPolicyManager = toolPolicyManager;
        _approvalGate = approvalGate;
        _localAgentRunner = localAgentRunner;
        _workspaceCatalogManager = workspaceCatalogManager;
        _agentTaskSessionTracker = agentTaskSessionTracker;
        _toolAuditManager = toolAuditManager;
        _agentModeManager = agentModeManager;
        _agentModeOptions = agentModeOptions.Value;
        _herdrSessionManager = herdrSessionManager;
        _herdrDelegationCoordinator = herdrDelegationCoordinator;
        _scopeResolver = scopeResolver;
        _herdrOptions = herdrOptions.Value;
        _currentChatUser = currentChatUser;
        _mediaDownloaders = mediaDownloaders;
        _outboundClients = outboundClients;
        _typingIndicators = typingIndicators;
        _progressReporters = progressReporters;
        _reactions = reactions;
        _keyboards = keyboards;
        _sessionAttachments = sessionAttachments;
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
        var command = await _commandManager.TryExecuteAsync(message, cancellationToken);
        if(command.Handled) {
            return command.Reply == null ? null : await SendCommandReplyAsync(message, command, cancellationToken);
        }

        if(message.ThreadId == null && await TryAnswerAgentQuestionAsync(message, cancellationToken) is { } answered) {
            return await SendSimpleReplyAsync(message, answered, cancellationToken);
        }

        var direct = await TryDeliverToSessionTopicAsync(message, cancellationToken);
        if(direct.Handled) {
            return direct.Reply == null ? null : await SendSimpleReplyAsync(message, direct.Reply, cancellationToken);
        }

        // Modo agente: el mensaje no pasa por la API rápida ni por el loop de tools de acá —
        // se lo lleva entero Claude Code local, con lo que esa instancia tenga configurado.
        if(await _agentModeManager.IsEnabledAsync(message.Channel.ToString(), message.ConversationId, cancellationToken)) {
            return await HandleAgentModeMessageAsync(message, cancellationToken);
        }

        var interactionId = await _manager.CreateInteractionRecordAsync(message, access, cancellationToken);

        // "Escribiendo…" + mensaje de progreso editable mientras dura el procesamiento (adjuntos +
        // llamada al modelo), para que el silencio de varios segundos no se sienta como que el bot
        // no recibió el mensaje.
        var feedback = ProcessingFeedback.Start(_typingIndicators, _progressReporters, message, _logger, cancellationToken);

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

            // MCP remoto: Anthropic resuelve estas tools del lado de ellos, así que conviven
            // sin problema con las tools locales de más abajo (esas sí pasan por nuestro loop).
            // Solo van los que tienen credenciales vigentes; uno sin credenciales o que hay que reconectar
            // haría fallar el turno entero, y se avisa solo si el usuario lo nombra.
            var turnServers = await _mcpServerManager.GetTurnServersAsync(cancellationToken);
            var mcpServers = turnServers.Ready;
            var localMcpTools = await _mcpLocalToolProvider.ListToolsAsync(cancellationToken);

            var scope = await _scopeResolver.ResolveAsync(message, cancellationToken);
            var request = new ClaudeRequest {
                SystemPrompt = await BuildSystemPromptAsync(localMcpTools, scope, cancellationToken),
                Messages = messages,
                MaxTokens = _options.MaxTokens,
                Effort = _options.Effort,
                Model = _options.Model,
                McpServers = mcpServers
            };

            var pendingSends = new List<PendingLocalDocumentSend>();
            var toolDefinitions = new List<ClaudeToolDefinition>();
            if(_localKnowledgeStore.IsEnabled) {
                toolDefinitions.AddRange(LocalKnowledgeClaudeTools.All);
            }

            toolDefinitions.AddRange(localMcpTools.Select(t => new ClaudeToolDefinition {
                Name = t.QualifiedName,
                Description = t.Description ?? $"Tool '{t.ToolName}' del MCP local '{t.ServerName}'.",
                InputSchema = t.InputSchema
            }));

            var workspaceRepositories = _workspaceCatalogManager.ListRepositories();
            if(workspaceRepositories.Count > 0) {
                toolDefinitions.Add(BuildRunAgentTaskToolDefinition(workspaceRepositories));
            }

            if(IsHerdrAvailable()) {
                toolDefinitions.AddRange(HerdrClaudeTools.For(_herdrOptions.AllowCreateSessions));
            }

            ClaudeResponse claudeResponse;
            var mcpFallbackNotice = McpAuthFailureDetector.UnavailableNotice(message.Text ?? string.Empty, turnServers.Unavailable);
            try {
                claudeResponse = await CallClaudeAsync(request, toolDefinitions, message, scope, pendingSends, cancellationToken);
            } catch(InvalidOperationException ex) when(request.McpServers.Count > 0 && McpAuthFailureDetector.TryGetServerName(ex.Message, out var failedServer)) {
                _logger.LogWarning("El MCP remoto '{Server}' no autenticó; se reintenta sin MCP remotos.", failedServer);
                request = new ClaudeRequest {
                    SystemPrompt = request.SystemPrompt,
                    Messages = request.Messages,
                    MaxTokens = request.MaxTokens,
                    Effort = request.Effort,
                    Model = request.Model,
                    CacheSystemPrompt = request.CacheSystemPrompt
                };
                claudeResponse = await CallClaudeAsync(request, toolDefinitions, message, scope, pendingSends, cancellationToken);
                await _mcpServerManager.MarkNeedsReconnectAsync(failedServer, cancellationToken);
                mcpFallbackNotice = McpAuthFailureDetector.AuthFailedNotice(failedServer);
            }

            // Ya tenemos la respuesta: lo que queda es persistencia rápida, no hace falta seguir mostrando "escribiendo…".
            await feedback.StopAsync();

            await _sessionManager.AppendAssistantMessageAsync(session, claudeResponse, cancellationToken);

            var responseText = claudeResponse.Text;
            if(string.IsNullOrWhiteSpace(responseText) && pendingSends.Count > 0) {
                responseText = pendingSends.Count == 1
                    ? $"Te envío el archivo `{pendingSends[0].File.FileName}`."
                    : $"Te envío {pendingSends.Count} archivos adjuntos.";
            }

            if(mcpFallbackNotice != null) {
                responseText = string.IsNullOrWhiteSpace(responseText) ? mcpFallbackNotice : $"{responseText}\n\n{mcpFallbackNotice}";
            }

            if(claudeResponse.IsRefusal) {
                _logger.LogWarning("Claude rechazó la solicitud. Categoría: {Category}", claudeResponse.RefusalCategory ?? "(sin categoría)");
                responseText = "No puedo ayudarte con eso.";
            } else if(claudeResponse.ToolRoundsExhausted) {
                responseText = string.IsNullOrWhiteSpace(responseText)
                    ? "Me quedé sin rondas de herramientas antes de terminar. Prueba acotando el pedido."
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
            await feedback.StopAsync();

            _logger.LogError(ex, "Error processing chat message {MessageId} on channel {Channel}", message.MessageId, message.Channel);
            try {
                await _manager.MarkFailedAsync(interactionId, ex.Message, cancellationToken);
            } catch(Exception markEx) when(!cancellationToken.IsCancellationRequested) {
                _logger.LogError(markEx, "No se pudo marcar como fallida la interacción {InteractionId}; el turno no se repite por eso.", interactionId);
            }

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

    /// <summary>
    /// Modo agente: todo el mensaje se lo lleva Claude Code local (permission-mode amplio, sin la
    /// política allow/ask/deny de acá — la aprobación real fue prender el modo, sólo el owner puede
    /// hacerlo). El session_id se persiste para <c>--resume</c>: cada mensaje siguiente continúa la
    /// misma conversación con Claude Code, no arranca de cero.
    /// Una vez que Claude Code terminó, lo que sigue (guardar la sesión, auditar, enviar la respuesta) no puede hacer
    /// fallar el turno: si fallara, el job volvería a la cola y Claude Code correría el mismo pedido otra vez. Solo un
    /// apagado que corta a Claude Code a mitad propaga la cancelación, para que el turno se retome al reiniciar.
    /// </summary>
    private async Task<OutboundChatMessage?> HandleAgentModeMessageAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        var channel = message.Channel.ToString();
        var userPrompt = BuildUserPrompt(message);

        if(string.IsNullOrWhiteSpace(_agentModeOptions.DefaultWorkingDirectory) || !Directory.Exists(_agentModeOptions.DefaultWorkingDirectory)) {
            var configError = "Modo agente sin `AgentMode:DefaultWorkingDirectory` configurado (o la carpeta no existe). Avísale al owner.";
            return await SendSimpleReplyAsync(message, configError, cancellationToken);
        }

        var state = await _agentModeManager.GetAsync(channel, message.ConversationId, cancellationToken);
        var feedback = ProcessingFeedback.Start(_typingIndicators, _progressReporters, message, _logger, cancellationToken);

        string? finalText = null;
        string? sessionId = null;
        var failed = false;

        try {
            await foreach(var agentEvent in _localAgentRunner.RunAsync(new AgentTaskRequest {
                Prompt = userPrompt,
                WorkingDirectory = _agentModeOptions.DefaultWorkingDirectory,
                ResumeSessionId = state?.ClaudeSessionId,
                PermissionMode = _agentModeOptions.PermissionMode,
                TimeoutSeconds = _agentModeOptions.TimeoutSeconds
            }, cancellationToken)) {
                sessionId ??= agentEvent.SessionId;
                if(agentEvent.Kind is AgentEventKind.Completed or AgentEventKind.Failed) {
                    finalText = agentEvent.Text;
                    failed = agentEvent.Kind == AgentEventKind.Failed;
                }
            }
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            failed = true;
            finalText = "Interrumpido por un apagado; se retoma al reiniciar.";
            throw;
        } catch(Exception ex) {
            _logger.LogError(ex, "Modo agente: error corriendo Claude Code local para {Channel}/{ConversationId}", channel, message.ConversationId);
            failed = true;
            finalText = "Ocurrió un error corriendo el modo agente. Prueba de nuevo o revisa los logs.";
        } finally {
            await feedback.StopAsync();
            await RecordAgentModeTurnAsync(message, userPrompt, sessionId, failed, finalText, cancellationToken);
        }

        var responseText = finalText ?? "(sin respuesta)";
        if(responseText.Length > _options.MaxResponseChars) {
            responseText = responseText[.._options.MaxResponseChars] + "\n\n[... respuesta truncada ...]";
        }

        var outbound = new OutboundChatMessage {
            Channel = message.Channel,
            ConversationId = message.ConversationId,
            ReplyToMessageId = message.MessageId,
            Text = responseText
        };

        if(ShouldSendViaOutboundClient(message.Channel)) {
            var outboundClient = _outboundClients.FirstOrDefault(c => c.Channel == message.Channel);
            if(outboundClient != null) {
                try {
                    await outboundClient.SendTextAsync(outbound, cancellationToken);
                } catch(Exception ex) {
                    _logger.LogError(ex, "Modo agente: Claude Code terminó pero no se pudo enviar la respuesta a {Channel}/{ConversationId}.", channel, message.ConversationId);
                }
            }
        }

        return outbound;
    }

    private async Task RecordAgentModeTurnAsync(
        InboundChatMessage message,
        string userPrompt,
        string? sessionId,
        bool failed,
        string? finalText,
        CancellationToken cancellationToken) {
        var channel = message.Channel.ToString();
        try {
            if(sessionId != null) {
                await _agentModeManager.UpdateSessionAsync(channel, message.ConversationId, sessionId, cancellationToken);
            }

            await _toolAuditManager.RecordAsync(new ToolExecutionAuditEntry {
                Channel = channel,
                ConversationId = message.ConversationId,
                SenderId = message.Sender.Id,
                ToolName = "agent_mode_message",
                ArgumentsSummary = SummarizeArguments(userPrompt),
                PolicyDecision = ToolPolicyAction.Allow,
                Outcome = failed ? "failed" : "executed",
                IsError = failed,
                ResultSummary = finalText
            }, cancellationToken);
        } catch(Exception ex) {
            _logger.LogError(ex, "Modo agente: no se pudo guardar la sesión o la auditoría de {Channel}/{ConversationId}.", channel, message.ConversationId);
        }
    }

    /// <summary>
    /// Punto único por el que pasa CUALQUIER tool (local knowledge o MCP local) antes de ejecutarse:
    /// política allow/ask/deny primero, y recién si corresponde, la ejecución real. Al modelo le
    /// llega el rechazo como <c>tool_result is_error</c> (vía excepción, que el loop de
    /// <c>ClaudeClient</c> ya traduce), nunca como un permiso silencioso.
    /// </summary>
    private async Task<string> ExecuteGatedToolAsync(
        ClaudeToolCall call,
        InboundChatMessage message,
        IConversationScope scope,
        List<PendingLocalDocumentSend> pendingSends,
        CancellationToken cancellationToken) {
        var decision = _toolPolicyManager.Evaluate(call.Name);
        if(call.Name == RunAgentTaskToolName && decision == ToolPolicyAction.Allow) {
            // Nunca en automático, pase lo que pase en la config: correr código real en un repo
            // SIEMPRE necesita un humano que apriete el botón. Un "deny" explícito sí se respeta.
            decision = ToolPolicyAction.Ask;
        }

        if(HerdrClaudeTools.RequiresApproval(call.Name) && decision == ToolPolicyAction.Allow) {
            decision = ToolPolicyAction.Ask;
        }

        var outcome = "allowed";
        string? resultText = null;
        var isError = false;

        try {
            if(decision == ToolPolicyAction.Deny) {
                outcome = "denied";
                throw new InvalidOperationException($"La política de herramientas rechaza '{call.Name}'.");
            }

            if(decision == ToolPolicyAction.Ask) {
                var approvalSummary = SummarizeArguments(call.InputJson);
                if(HerdrClaudeTools.RequiresApproval(call.Name)) {
                    if(!IsHerdrAvailable()) {
                        throw new InvalidOperationException("Las sesiones de herdr solo están disponibles para el owner con Herdr:Enabled.");
                    }

                    outcome = "invalid";
                    approvalSummary = await HerdrClaudeTools.DescribeForApprovalAsync(_herdrDelegationCoordinator, scope, call, cancellationToken);
                }

                var approval = await _approvalGate.RequestApprovalAsync(
                    message.Channel.ToString(), message.ConversationId, call.Name, approvalSummary, message.Sender.Id, cancellationToken);

                outcome = approval switch {
                    ApprovalDecision.Approved => "approved",
                    ApprovalDecision.Rejected => "rejected",
                    ApprovalDecision.TimedOut => "timed_out",
                    _ => "unavailable"
                };

                if(approval != ApprovalDecision.Approved) {
                    var reason = approval switch {
                        ApprovalDecision.Rejected => "el usuario la rechazó",
                        ApprovalDecision.TimedOut => "nadie respondió a tiempo",
                        _ => "no se pudo pedir aprobación en este canal"
                    };
                    throw new InvalidOperationException($"Ejecución de '{call.Name}' cancelada: {reason}.");
                }
            }

            if(call.Name.StartsWith("mcp__", StringComparison.Ordinal)) {
                var result = await _mcpLocalToolProvider.CallToolAsync(call.Name, call.InputJson, cancellationToken);
                isError = result.IsError;
                resultText = result.Text;
                if(result.IsError) {
                    throw new InvalidOperationException(result.Text);
                }

                return result.Text;
            }

            if(call.Name == RunAgentTaskToolName) {
                resultText = await ExecuteRunAgentTaskAsync(call, message, cancellationToken);
                return resultText;
            }

            if(HerdrClaudeTools.Handles(call.Name)) {
                if(!IsHerdrAvailable()) {
                    throw new InvalidOperationException("Las sesiones de herdr solo están disponibles para el owner con Herdr:Enabled.");
                }

                var herdrContext = new HerdrToolContext(
                    _herdrSessionManager,
                    _herdrDelegationCoordinator,
                    new HerdrRequester(message.Channel, message.ConversationId, message.Sender.Id, message.MessageId),
                    scope);
                resultText = await HerdrClaudeTools.ExecuteAsync(herdrContext, call, cancellationToken);
                return resultText;
            }

            resultText = await LocalKnowledgeClaudeTools.ExecuteAsync(_localKnowledgeStore, call, pendingSends, cancellationToken);
            return resultText;
        } catch(Exception ex) {
            isError = true;
            resultText ??= ex.Message;
            throw;
        } finally {
            await _toolAuditManager.RecordAsync(new ToolExecutionAuditEntry {
                Channel = message.Channel.ToString(),
                ConversationId = message.ConversationId,
                SenderId = message.Sender.Id,
                ToolName = call.Name,
                ArgumentsSummary = SummarizeArguments(call.InputJson),
                PolicyDecision = decision,
                Outcome = outcome,
                IsError = isError,
                ResultSummary = resultText
            }, cancellationToken);
        }
    }

    private Task<ClaudeResponse> CallClaudeAsync(
        ClaudeRequest request,
        List<ClaudeToolDefinition> toolDefinitions,
        InboundChatMessage message,
        IConversationScope scope,
        List<PendingLocalDocumentSend> pendingSends,
        CancellationToken cancellationToken) {
        if(toolDefinitions.Count == 0) {
            return _claudeClient.CompleteAsync(request, cancellationToken);
        }

        return _claudeClient.CompleteWithToolsAsync(
            request,
            toolDefinitions,
            (call, ct) => ExecuteGatedToolAsync(call, message, scope, pendingSends, ct),
            _localKnowledgeStore.MaxToolRounds,
            cancellationToken);
    }

    /// <summary>
    /// En el tema de una sesión el texto va directo a su agente, sin Claude ni aprobación: escribir ahí es hablarle
    /// al agente. La respuesta llega al tema cuando termina, como respuesta al mensaje. Un adjunto se guarda en disco
    /// y al agente le llega su ruta. Un /comando que no es del bot va tal cual (sin el «@bot» del menú) y uno con «//»
    /// va con una sola barra; si el mensaje responde o cita otro, el agente recibe esa cita como contexto. El acuse es
    /// una reacción, que no gasta el cupo de mensajes del grupo; solo si no se puede poner se contesta con texto.
    /// </summary>
    private async Task<(bool Handled, string? Reply)> TryDeliverToSessionTopicAsync(InboundChatMessage message, CancellationToken cancellationToken) {
        var hasAttachments = message.Attachments.Count > 0;
        if(!_herdrOptions.DirectTopicMessages || message.ThreadId == null
            || (!hasAttachments && string.IsNullOrWhiteSpace(message.Text)) || !IsHerdrAvailable()) {
            return (false, null);
        }

        if(await _scopeResolver.ResolveAsync(message, cancellationToken) is not SessionConversationScope topic) {
            return (false, null);
        }

        if(topic.IsClosed) {
            return (true, $"⚠️ La sesión «{topic.Name}» está cerrada: no le entregué tu mensaje. Escribe en el tema General o en el tema de otra sesión.");
        }

        if(topic.Number == null) {
            return (true, $"⚠️ No encuentro abierta la sesión «{topic.Name}» en herdr: no le entregué tu mensaje.");
        }

        if(hasAttachments) {
            return (true, await _sessionAttachments.AcceptAsync(message, topic.Selector, cancellationToken));
        }

        if(await TryAnswerAgentQuestionAsync(message, cancellationToken) is { } answered) {
            return (true, answered);
        }

        await _sessionAttachments.FlushPendingAsync(message.Channel, message.ConversationId, cancellationToken);
        try {
            var requester = new HerdrRequester(message.Channel, message.ConversationId, message.Sender.Id, message.MessageId);
            var prompt = SessionTopicPrompt.Build(message.Text, message.QuotedText);
            var ticket = await _herdrDelegationCoordinator.DelegateDirectAsync(topic.Selector, prompt, requester, cancellationToken);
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

    /// <summary>
    /// El texto de quien tocó «Otro…» en una pregunta de un agente va a esa pregunta, no al agente ni a Claude: en el
    /// tema de la sesión, una vez revisado que el tema sigue con su sesión; fuera de los temas, antes de llamar a Claude.
    /// </summary>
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

    private bool IsHerdrAvailable() {
        return _herdrOptions.Enabled && _currentChatUser.IsAtLeast(ChatRoles.Owner);
    }

    private static ClaudeToolDefinition BuildRunAgentTaskToolDefinition(IReadOnlyList<WorkspaceRepositorySummary> repositories) {
        var names = string.Join(", ", repositories.Select(r => r.Name));
        return new ClaudeToolDefinition {
            Name = RunAgentTaskToolName,
            Description =
                "Ejecuta una tarea de programación real en un repositorio local usando Claude Code (lee, edita, corre builds y tests). " +
                "Úsala cuando el pedido implique modificar archivos, ejecutar comandos, o iterar hasta que algo compile o pasen los tests. " +
                "Para preguntas de sólo lectura, prefiere las tools de MCP local si están disponibles. " +
                $"Repos disponibles: {names}. Siempre requiere aprobación humana antes de correr.",
            InputSchema = new Dictionary<string, object> {
                ["type"] = "object",
                ["properties"] = new Dictionary<string, object> {
                    ["repository"] = new Dictionary<string, object> {
                        ["type"] = "string",
                        ["description"] = $"Nombre exacto del repo, uno de: {names}."
                    },
                    ["task"] = new Dictionary<string, object> {
                        ["type"] = "string",
                        ["description"] = "Instrucción completa y autocontenida para el agente de código — no asumas que tiene contexto previo."
                    },
                    ["continue_session"] = new Dictionary<string, object> {
                        ["type"] = "boolean",
                        ["description"] = "true para continuar la última tarea de este mismo repo en esta conversación, en vez de arrancar de cero."
                    }
                },
                ["required"] = new[] { "repository", "task" }
            }
        };
    }

    private async Task<string> ExecuteRunAgentTaskAsync(ClaudeToolCall call, InboundChatMessage message, CancellationToken cancellationToken) {
        using var input = JsonDocument.Parse(string.IsNullOrWhiteSpace(call.InputJson) ? "{}" : call.InputJson);
        var root = input.RootElement;

        var repository = root.TryGetProperty("repository", out var repoProp) ? repoProp.GetString() : null;
        var task = root.TryGetProperty("task", out var taskProp) ? taskProp.GetString() : null;
        var continueSession = root.TryGetProperty("continue_session", out var continueProp) && continueProp.ValueKind == JsonValueKind.True;

        if(string.IsNullOrWhiteSpace(repository) || string.IsNullOrWhiteSpace(task)) {
            throw new InvalidOperationException("run_agent_task requiere 'repository' y 'task'.");
        }

        var workingDirectory = _workspaceCatalogManager.ResolvePath(repository);
        if(workingDirectory == null) {
            var available = string.Join(", ", _workspaceCatalogManager.ListRepositories().Select(r => r.Name));
            throw new InvalidOperationException($"'{repository}' no está en el catálogo de workspaces. Repos disponibles: {available}.");
        }

        var channel = message.Channel.ToString();
        var resumeSessionId = continueSession ? _agentTaskSessionTracker.TryGet(channel, message.ConversationId, repository) : null;

        var progress = _progressReporters.FirstOrDefault(p => p.Channel == message.Channel);
        var progressHandle = progress != null
            ? await progress.StartAsync(message.ConversationId, $"🤖 Corriendo tarea en '{repository}'…", cancellationToken)
            : null;

        var filesTouched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? finalText = null;
        string? sessionId = null;
        double? costUsd = null;
        var failed = false;
        var lastProgressUpdateUtc = DateTime.MinValue;

        await foreach(var agentEvent in _localAgentRunner.RunAsync(new AgentTaskRequest {
            Prompt = task,
            WorkingDirectory = workingDirectory,
            ResumeSessionId = resumeSessionId
        }, cancellationToken)) {
            sessionId ??= agentEvent.SessionId;

            if(agentEvent.Kind == AgentEventKind.ToolUse) {
                if(agentEvent.ToolName is "Edit" or "Write" && TryGetToolInputFilePath(agentEvent.ToolInputJson, out var touchedPath)) {
                    filesTouched.Add(touchedPath);
                }

                if(progress != null && progressHandle != null && DateTime.UtcNow - lastProgressUpdateUtc > TimeSpan.FromSeconds(3)) {
                    await progress.UpdateAsync(message.ConversationId, progressHandle, $"🤖 '{repository}': usando {agentEvent.ToolName}…", cancellationToken);
                    lastProgressUpdateUtc = DateTime.UtcNow;
                }
            } else if(agentEvent.Kind is AgentEventKind.Completed or AgentEventKind.Failed) {
                finalText = agentEvent.Text;
                costUsd = agentEvent.TotalCostUsd;
                failed = agentEvent.Kind == AgentEventKind.Failed;
            }
        }

        if(sessionId != null) {
            _agentTaskSessionTracker.Set(channel, message.ConversationId, repository, sessionId);
        }

        if(progress != null && progressHandle != null) {
            var finalStatus = failed ? $"❌ Tarea en '{repository}' falló." : $"✅ Tarea en '{repository}' terminada.";
            await progress.UpdateAsync(message.ConversationId, progressHandle, finalStatus, cancellationToken);
        }

        // Al modelo le vuelve un resumen (texto final de Claude Code + archivos tocados + costo), nunca el log completo:
        // si no, el contexto se llena de ruido en tareas largas.
        var summary = JsonSerializer.Serialize(new {
            repository,
            session_id = sessionId,
            succeeded = !failed,
            files_touched = filesTouched.ToArray(),
            cost_usd = costUsd,
            result = finalText ?? "(sin resultado)"
        });

        if(failed) {
            throw new InvalidOperationException(summary);
        }

        return summary;
    }

    private static bool TryGetToolInputFilePath(string? toolInputJson, out string filePath) {
        filePath = string.Empty;
        if(string.IsNullOrWhiteSpace(toolInputJson)) {
            return false;
        }

        try {
            using var document = JsonDocument.Parse(toolInputJson);
            if(document.RootElement.TryGetProperty("file_path", out var pathProp) && pathProp.ValueKind == JsonValueKind.String) {
                filePath = pathProp.GetString() ?? string.Empty;
                return !string.IsNullOrEmpty(filePath);
            }
        } catch(JsonException) {
            // input no-JSON o inesperado: no es crítico, simplemente no se registra el archivo tocado.
        }

        return false;
    }

    private static string SummarizeArguments(string inputJson) {
        if(string.IsNullOrWhiteSpace(inputJson)) {
            return "(sin argumentos)";
        }

        return inputJson.Length > 300 ? inputJson[..300] + "…" : inputJson;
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

    /// <summary>
    /// Con botones si el comando los trae y el canal los tiene; si no, o si fallan, solo el texto.
    /// Nunca propaga un error de entrega: el comando ya hizo su efecto y reintentarlo lo repetiría.
    /// </summary>
    private async Task<OutboundChatMessage?> SendCommandReplyAsync(InboundChatMessage message, ChatCommandResult command, CancellationToken cancellationToken) {
        var keyboard = command.Keyboard != null && ShouldSendViaOutboundClient(message.Channel)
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

    private async Task<string> BuildSystemPromptAsync(IReadOnlyList<McpToolDescriptor> localMcpTools, IConversationScope scope, CancellationToken cancellationToken) {
        var prompt = _options.SystemPrompt +
            " Usa español neutro con tuteo, nunca voseo. Tus respuestas se leen en un chat de teléfono: usa Markdown simple " +
            "(negritas, cursivas, listas, `código` y bloques de código). Cuando el usuario pida una tabla, o compares varios elementos " +
            "por los mismos campos, usa una tabla Markdown de hasta 3 columnas, con encabezados cortos (1 a 3 palabras) y celdas " +
            "concisas: una idea por celda, de menos de 80 caracteres y sin saltos de línea. Pon en la primera columna el nombre que " +
            "identifica la fila. El bot adapta la tabla al teléfono: si es angosta la muestra alineada y si es ancha muestra cada fila " +
            "como tarjeta, con la primera columna de título. Si hacen falta más de 3 columnas, usa una lista.";

        if(_localKnowledgeStore.IsEnabled) {
            prompt +=
                " Tienes acceso a un sandbox local llamado IA-test con documentos del usuario. " +
                "Cuando te pidan listar, buscar, leer o analizar documentos de esa carpeta, usa las herramientas " +
                "list_local_documents, search_local_documents y read_local_document. " +
                "Cuando el usuario pida el archivo, descargarlo, mandárselo o adjuntarlo, usa send_local_document. " +
                "Cita la ruta relativa del archivo cuando bases la respuesta en un documento. " +
                "No inventes contenido de archivos que no hayas leído con las herramientas. " +
                "IA-test es UN sandbox entre varios posibles: no asumas que 'no existe en IA-test' significa " +
                "'no existe en ningún lado' si hay otras herramientas de archivos disponibles (ver más abajo). " +
                "Antes de responder, respeta el guion operativo inyectado más abajo (rol, accesos, límites y tono).";
        }

        // Nombres de server distintos (config Mcp:Local) para no repetir "filesystem" si hay más de uno.
        var localServerNames = localMcpTools.Select(t => t.ServerName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if(localServerNames.Count > 0) {
            prompt +=
                $" Además, tienes herramientas conectadas a la máquina local vía MCP (servers: {string.Join(", ", localServerNames)}), " +
                "con nombre mcp__<server>__<tool> — cada una accede a una carpeta o recurso real de la máquina, distinto de IA-test. " +
                "Fíjate en el nombre y la descripción de cada una en la lista de herramientas disponible: si el pedido no encaja " +
                "con IA-test (otra carpeta, otro nombre), prueba con la tool de MCP local correspondiente antes de asumir que algo no existe.";
        }

        if(IsHerdrAvailable()) {
            prompt +=
                " También coordinas las sesiones de agentes que el usuario tiene abiertas en herdr (pestañas de su terminal), como su delegado. " +
                $"Usa {HerdrClaudeTools.ListSessions} para el radar (pestaña, estado, si es writable, resumen y últimas líneas) y " +
                $"{HerdrClaudeTools.ReadSession} para leer más de una en particular. " +
                "Cuando te pregunten en qué va el trabajo, responde con un resumen breve y ordenado por sesión, sin copiar pantallas completas. " +
                "Si te piden una tabla de las sesiones, usa exactamente estas columnas: «Space/pestaña» (el nombre de la pestaña), " +
                "«Tarea y descripción» (qué es la tarea, no en qué va) y «Pendiente por hacer» (en qué quedó y si espera alguna acción " +
                "del usuario, como aprobar un permiso, responder una pregunta o revisar un resultado). Saca los datos del radar y, si no " +
                $"alcanzan, de {HerdrClaudeTools.ReadSession}; si no sabes algo, escribe «sin datos» en vez de suponerlo. " +
                "Cuando te pidan delegar o mandar una tarea, identifica con el radar a qué sesión corresponde y redacta una instrucción clara y autocontenida; " +
                $"luego llama a {HerdrClaudeTools.DelegateTask}: el usuario verá la sesión y la instrucción con botones para aprobar o rechazar. " +
                "Si dudas entre varias sesiones, pregunta antes. Solo puedes escribir en sesiones writable; las demás son de solo lectura y no debes intentarlo. " +
                "Si hace falta información de otra sesión, léela primero e incluye lo relevante dentro de la instrucción. " +
                "Cuando la herramienta confirme el envío, di que quedó enviada (o en cola) y que le avisarás al terminar; no inventes el resultado. " +
                $"Si rechazan la aprobación, pregunta qué ajustar. Para cerrar la pestaña de una sesión usa {HerdrClaudeTools.CloseSession}, y " +
                $"{HerdrClaudeTools.ListDelegations} para ver lo que sigue en curso." +
                (string.IsNullOrWhiteSpace(_herdrOptions.BotMaintenanceSessionName)
                    ? string.Empty
                    : $" Para compilar, probar, reiniciar o cambiar este mismo bot (IAConector), delega en la sesión «{_herdrOptions.BotMaintenanceSessionName}» " +
                      $"con {HerdrClaudeTools.DelegateTask} y no uses {RunAgentTaskToolName}: el agente de código corre dentro del bot y reiniciar la API lo corta a mitad de la tarea.") +
                (_herdrOptions.AllowCreateSessions ? $" Para abrir una sesión nueva usa {HerdrClaudeTools.CreateSession}." : string.Empty) +
                scope.PromptAddendum;
        }

        if(!_localKnowledgeStore.IsEnabled && localServerNames.Count == 0) {
            return prompt;
        }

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
