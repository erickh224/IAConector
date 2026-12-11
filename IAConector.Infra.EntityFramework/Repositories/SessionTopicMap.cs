using IAConector.Domain.Models;
using IAConector.Abstractions.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IAConector.Infra.EntityFramework.Repositories;

public sealed class SessionTopicMap : ISessionTopicMap {

    private readonly IAConectorDbContext _dbContext;

    public SessionTopicMap(IAConectorDbContext dbContext) {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<SessionTopicLink>> ListAsync(string channel, string chatId, CancellationToken cancellationToken = default) {
        var topics = await Topics(channel, chatId).OrderBy(x => x.CreatedAt).ToListAsync(cancellationToken);
        return topics.Select(ToLink).ToList();
    }

    public async Task<SessionTopicLink?> FindByThreadAsync(string channel, string chatId, long threadId, CancellationToken cancellationToken = default) {
        var topic = await Topics(channel, chatId).FirstOrDefaultAsync(x => x.ThreadId == threadId, cancellationToken);
        return topic == null ? null : ToLink(topic);
    }

    public async Task<SessionTopicLink?> FindBySessionAsync(string channel, string chatId, string terminalId, string paneId, CancellationToken cancellationToken = default) {
        var terminal = NullIfEmpty(terminalId);
        var topic = terminal == null ? null : await Topics(channel, chatId).FirstOrDefaultAsync(x => x.TerminalId == terminal, cancellationToken);
        topic ??= await Topics(channel, chatId).FirstOrDefaultAsync(x => x.TerminalId == null && x.PaneId == paneId, cancellationToken);
        return topic == null ? null : ToLink(topic);
    }

    public async Task SaveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default) {
        var topics = _dbContext.Set<SessionTopic>().Where(x => x.Channel == channel && x.ChatId == chatId);
        var terminal = NullIfEmpty(link.TerminalId);
        var topic = terminal == null ? null : await topics.FirstOrDefaultAsync(x => x.TerminalId == terminal, cancellationToken);
        topic ??= await topics.FirstOrDefaultAsync(x => x.ThreadId == link.ThreadId, cancellationToken);
        topic ??= await topics.FirstOrDefaultAsync(x => x.TerminalId == null && x.PaneId == link.PaneId, cancellationToken);
        if(topic == null) {
            topic = new SessionTopic { Id = Guid.NewGuid(), Channel = channel, ChatId = chatId };
            _dbContext.Set<SessionTopic>().Add(topic);
        }

        topic.PaneId = link.PaneId;
        topic.TerminalId = terminal;
        topic.ThreadId = link.ThreadId;
        topic.Name = link.Name;
        topic.State = link.State.ToString();
        topic.RecreatedAfterDeletion = link.RecreatedAfterDeletion;
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default) {
        await _dbContext.Set<SessionTopic>()
            .Where(x => x.Channel == channel && x.ChatId == chatId && x.ThreadId == link.ThreadId)
            .ExecuteDeleteAsync(cancellationToken);
    }

    private IQueryable<SessionTopic> Topics(string channel, string chatId) {
        return _dbContext.Set<SessionTopic>().AsNoTracking().Where(x => x.Channel == channel && x.ChatId == chatId);
    }

    private static SessionTopicLink ToLink(SessionTopic topic) {
        return new SessionTopicLink(topic.PaneId, topic.ThreadId, topic.Name, Enum.Parse<SessionTopicState>(topic.State), topic.RecreatedAfterDeletion, topic.TerminalId ?? string.Empty);
    }

    private static string? NullIfEmpty(string? value) {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
