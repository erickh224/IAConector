using IAConector.Application.Options;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;
using Maxxa.Shared.Abstractions.Ai;
using Maxxa.Shared.Abstractions.Persistence;
using Maxxa.Shared.Abstractions.Persistence.Specifications;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.AgentSessions;

internal class AgentSessionManager : IAgentSessionManager {

    private readonly IUnitOfWork _unitOfWork;
    private readonly ChatAssistantOptions _options;

    public AgentSessionManager(IUnitOfWork unitOfWork, IOptions<ChatAssistantOptions> options) {
        _unitOfWork = unitOfWork;
        _options = options.Value;
    }

    public async Task<AgentSession> GetOrCreateActiveAsync(string channel, string conversationId, Guid? principalId, string? model, CancellationToken cancellationToken = default) {
        var session = await GetActiveAsync(channel, conversationId, cancellationToken);

        if(session != null && IsExpired(session)) {
            await CloseAsync(session, AgentSessionClosedReason.IdleTimeout, cancellationToken);
            session = null;
        }

        if(session != null) {
            return session;
        }

        session = new AgentSession {
            Id = Guid.NewGuid(),
            Channel = channel,
            ConversationId = conversationId,
            PrincipalId = principalId,
            Status = AgentSessionStatus.Active,
            Model = model,
            CreatedAt = DateTime.UtcNow,
            LastActivityAt = DateTime.UtcNow
        };

        await _unitOfWork.Repository<AgentSession>().AddAsync(session, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return session;
    }

    public Task<AgentSession?> GetActiveAsync(string channel, string conversationId, CancellationToken cancellationToken = default) {
        var spec = new GenericSpecification<AgentSession>(x =>
            x.Channel == channel && x.ConversationId == conversationId && x.Status == AgentSessionStatus.Active, limit: 1);
        spec.AddOrderByDescending(x => x.CreatedAt);
        return _unitOfWork.Repository<AgentSession>().FirstOrDefaultAsync(spec, cancellationToken);
    }

    public async Task<List<ClaudeMessage>> GetHistoryAsync(Guid sessionId, int maxMessages, CancellationToken cancellationToken = default) {
        var limit = maxMessages <= 0 ? 20 : maxMessages;

        // Se traen los últimos N y se reordenan: cortar por el principio dejaría el historial
        // sin los turnos recientes, que son los que más importan.
        var spec = new GenericSpecification<AgentMessage>(x => x.SessionId == sessionId, limit: limit);
        spec.AddOrderByDescending(x => x.Sequence);
        var recent = await _unitOfWork.Repository<AgentMessage>().ListAsync(spec, cancellationToken);

        var ordered = recent.OrderBy(x => x.Sequence).ToList();

        // El historial tiene que empezar en un turno de usuario: si el recorte dejó
        // un assistant arriba, la API rechaza el request.
        while(ordered.Count > 0 && !string.Equals(ordered[0].Role, ClaudeRoles.User, StringComparison.Ordinal)) {
            ordered.RemoveAt(0);
        }

        return ordered.Select(ToClaudeMessage).ToList();
    }

    public async Task AppendUserMessageAsync(AgentSession session, string text, CancellationToken cancellationToken = default) {
        var message = new AgentMessage {
            Id = Guid.NewGuid(),
            SessionId = session.Id,
            Sequence = ++session.MessageCount,
            Role = ClaudeRoles.User,
            Text = text,
            CreatedAt = DateTime.UtcNow
        };

        await _unitOfWork.Repository<AgentMessage>().AddAsync(message, cancellationToken);
        await TouchAsync(session, cancellationToken);
    }

    public async Task AppendAssistantMessageAsync(AgentSession session, ClaudeResponse response, CancellationToken cancellationToken = default) {
        var message = new AgentMessage {
            Id = Guid.NewGuid(),
            SessionId = session.Id,
            Sequence = ++session.MessageCount,
            Role = ClaudeRoles.Assistant,
            Text = response.Text,
            RawContentJson = response.RawContentJson,
            InputTokens = response.InputTokens,
            OutputTokens = response.OutputTokens,
            StopReason = response.StopReason,
            CreatedAt = DateTime.UtcNow
        };

        session.TotalInputTokens += response.InputTokens;
        session.TotalOutputTokens += response.OutputTokens;
        session.TotalCacheReadTokens += response.CacheReadInputTokens;
        if(string.IsNullOrWhiteSpace(session.Model)) {
            session.Model = response.Model;
        }

        await _unitOfWork.Repository<AgentMessage>().AddAsync(message, cancellationToken);
        await TouchAsync(session, cancellationToken);
    }

    public async Task<AgentSession?> CloseActiveAsync(string channel, string conversationId, string reason, CancellationToken cancellationToken = default) {
        var session = await GetActiveAsync(channel, conversationId, cancellationToken);
        if(session == null) {
            return null;
        }

        await CloseAsync(session, reason, cancellationToken);
        return session;
    }

    private async Task CloseAsync(AgentSession session, string reason, CancellationToken cancellationToken) {
        session.Status = AgentSessionStatus.Closed;
        session.ClosedAt = DateTime.UtcNow;
        session.ClosedReason = reason;
        await _unitOfWork.Repository<AgentSession>().UpdateAsync(session, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task TouchAsync(AgentSession session, CancellationToken cancellationToken) {
        session.LastActivityAt = DateTime.UtcNow;
        await _unitOfWork.Repository<AgentSession>().UpdateAsync(session, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private bool IsExpired(AgentSession session) {
        var timeout = _options.SessionIdleTimeoutMinutes;
        if(timeout <= 0) {
            return false;
        }

        var last = session.LastActivityAt ?? session.CreatedAt;
        return DateTime.UtcNow - last > TimeSpan.FromMinutes(timeout);
    }

    private static ClaudeMessage ToClaudeMessage(AgentMessage message) {
        if(!string.IsNullOrWhiteSpace(message.RawContentJson)) {
            return ClaudeMessage.FromRaw(message.Role, message.RawContentJson!);
        }

        return ClaudeMessage.FromText(message.Role, message.Text ?? string.Empty);
    }
}
