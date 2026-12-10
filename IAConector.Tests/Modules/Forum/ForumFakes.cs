using Maxxa.Shared.Abstractions.Chat;
using Maxxa.Shared.Abstractions.Persistence;
using Microsoft.Extensions.Options;

namespace IAConector.Tests.Modules.Forum;

internal sealed class InMemorySessionTopicMap : ISessionTopicMap {
    public Dictionary<string, SessionTopicLink> Links { get; } = new(StringComparer.Ordinal);

    public Task<IReadOnlyList<SessionTopicLink>> ListAsync(string channel, string chatId, CancellationToken cancellationToken = default) {
        return Task.FromResult<IReadOnlyList<SessionTopicLink>>(Links.Values.ToList());
    }

    public Task<SessionTopicLink?> FindByThreadAsync(string channel, string chatId, long threadId, CancellationToken cancellationToken = default) {
        return Task.FromResult(Links.Values.FirstOrDefault(l => l.ThreadId == threadId));
    }

    public Task<SessionTopicLink?> FindByPaneAsync(string channel, string chatId, string paneId, CancellationToken cancellationToken = default) {
        return Task.FromResult(Links.GetValueOrDefault(paneId));
    }

    public Task SaveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default) {
        Links[link.PaneId] = link;
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string channel, string chatId, string paneId, CancellationToken cancellationToken = default) {
        Links.Remove(paneId);
        return Task.CompletedTask;
    }
}

internal sealed class FakeTopicGateway : IChatTopicGateway {
    private long _nextThreadId = 100;

    public List<string> Calls { get; } = [];
    public HashSet<long> Deleted { get; } = [];
    public bool FailCreates { get; set; }

    public ChatChannel Channel => ChatChannel.Telegram;

    public Task<long> CreateTopicAsync(string chatId, string name, CancellationToken cancellationToken = default) {
        if(FailCreates) {
            throw new InvalidOperationException("Telegram createForumTopic failed (400): not enough rights");
        }

        var threadId = _nextThreadId++;
        Calls.Add($"create {threadId} {name}");
        return Task.FromResult(threadId);
    }

    public Task RenameTopicAsync(ChatAddress topic, string name, CancellationToken cancellationToken = default) {
        ThrowIfDeleted(topic);
        Calls.Add($"rename {topic.ThreadId} {name}");
        return Task.CompletedTask;
    }

    public Task CloseTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default) {
        ThrowIfDeleted(topic);
        Calls.Add($"close {topic.ThreadId}");
        return Task.CompletedTask;
    }

    public Task ReopenTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default) {
        ThrowIfDeleted(topic);
        Calls.Add($"reopen {topic.ThreadId}");
        return Task.CompletedTask;
    }

    public Task DeleteTopicAsync(ChatAddress topic, CancellationToken cancellationToken = default) {
        ThrowIfDeleted(topic);
        Calls.Add($"delete {topic.ThreadId}");
        Deleted.Add(topic.ThreadId!.Value);
        return Task.CompletedTask;
    }

    private void ThrowIfDeleted(ChatAddress topic) {
        if(Deleted.Contains(topic.ThreadId!.Value)) {
            throw new ChatTopicNotFoundException("borrado");
        }
    }
}

internal sealed class StaticOptions<T>(T value) : IOptionsMonitor<T> {
    public T CurrentValue => value;

    public T Get(string? name) => value;

    public IDisposable? OnChange(Action<T, string?> listener) => null;
}
