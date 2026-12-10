using IAConector.Domain.Models;
using IAConector.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework.Repositories;

public sealed class SessionTopicMap : ISessionTopicMap {

    private readonly PosgreSqlDbContext _dbContext;

    public SessionTopicMap(PosgreSqlDbContext dbContext) {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<SessionTopicLink>> ListAsync(string channel, string chatId, CancellationToken cancellationToken = default) {
        return await Topics(channel, chatId)
            .OrderBy(x => x.CreatedAt)
            .Select(x => new SessionTopicLink(x.PaneId, x.ThreadId, x.Name, Enum.Parse<SessionTopicState>(x.State), x.RecreatedAfterDeletion))
            .ToListAsync(cancellationToken);
    }

    public Task<SessionTopicLink?> FindByThreadAsync(string channel, string chatId, long threadId, CancellationToken cancellationToken = default) {
        return Topics(channel, chatId)
            .Where(x => x.ThreadId == threadId)
            .Select(x => new SessionTopicLink(x.PaneId, x.ThreadId, x.Name, Enum.Parse<SessionTopicState>(x.State), x.RecreatedAfterDeletion))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public Task<SessionTopicLink?> FindByPaneAsync(string channel, string chatId, string paneId, CancellationToken cancellationToken = default) {
        return Topics(channel, chatId)
            .Where(x => x.PaneId == paneId)
            .Select(x => new SessionTopicLink(x.PaneId, x.ThreadId, x.Name, Enum.Parse<SessionTopicState>(x.State), x.RecreatedAfterDeletion))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task SaveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default) {
        var topic = await _dbContext.Set<SessionTopic>()
            .FirstOrDefaultAsync(x => x.Channel == channel && x.ChatId == chatId && x.PaneId == link.PaneId, cancellationToken);
        if(topic == null) {
            topic = new SessionTopic { Id = Guid.NewGuid(), Channel = channel, ChatId = chatId, PaneId = link.PaneId };
            _dbContext.Set<SessionTopic>().Add(topic);
        }

        topic.ThreadId = link.ThreadId;
        topic.Name = link.Name;
        topic.State = link.State.ToString();
        topic.RecreatedAfterDeletion = link.RecreatedAfterDeletion;
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(string channel, string chatId, string paneId, CancellationToken cancellationToken = default) {
        await _dbContext.Set<SessionTopic>()
            .Where(x => x.Channel == channel && x.ChatId == chatId && x.PaneId == paneId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<SessionTopic> Topics(string channel, string chatId) {
        return _dbContext.Set<SessionTopic>().AsNoTracking().Where(x => x.Channel == channel && x.ChatId == chatId);
    }
}
