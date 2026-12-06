using IAConector.Domain.Models;
using Maxxa.Shared.Abstractions.Persistence;
using Maxxa.Shared.Abstractions.Persistence.Specifications;

namespace IAConector.Application.Modules.AgentMode;

internal class AgentModeManager : IAgentModeManager {

    private readonly IUnitOfWork _unitOfWork;

    public AgentModeManager(IUnitOfWork unitOfWork) {
        _unitOfWork = unitOfWork;
    }

    public async Task<bool> IsEnabledAsync(string channel, string conversationId, CancellationToken cancellationToken = default) {
        var state = await GetAsync(channel, conversationId, cancellationToken);
        return state?.Enabled ?? false;
    }

    public Task<AgentModeState?> GetAsync(string channel, string conversationId, CancellationToken cancellationToken = default) {
        var spec = new GenericSpecification<AgentModeState>(x => x.Channel == channel && x.ConversationId == conversationId, limit: 1);
        return _unitOfWork.Repository<AgentModeState>().FirstOrDefaultAsync(spec, cancellationToken);
    }

    public async Task SetEnabledAsync(string channel, string conversationId, bool enabled, CancellationToken cancellationToken = default) {
        var state = await GetAsync(channel, conversationId, cancellationToken);
        if(state == null) {
            state = new AgentModeState {
                Id = Guid.NewGuid(),
                Channel = channel,
                ConversationId = conversationId,
                Enabled = enabled,
                CreatedAt = DateTime.UtcNow
            };
            await _unitOfWork.Repository<AgentModeState>().AddAsync(state, cancellationToken);
        } else {
            state.Enabled = enabled;
            if(!enabled) {
                // Apagarlo descarta la continuidad: la próxima vez que se prenda, arranca de cero.
                state.ClaudeSessionId = null;
            }
            await _unitOfWork.Repository<AgentModeState>().UpdateAsync(state, cancellationToken);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateSessionAsync(string channel, string conversationId, string sessionId, CancellationToken cancellationToken = default) {
        var state = await GetAsync(channel, conversationId, cancellationToken);
        if(state == null) {
            return;
        }

        state.ClaudeSessionId = sessionId;
        state.LastActivityAt = DateTime.UtcNow;
        await _unitOfWork.Repository<AgentModeState>().UpdateAsync(state, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
