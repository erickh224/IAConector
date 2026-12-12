using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.Options;

namespace IAConector.Tests.Modules.Forum;

internal sealed class InMemorySessionTopicMap : ISessionTopicMap {
    private readonly List<SessionTopicLink> _rows = [];

    /// <summary>Los temas por su clave (terminal, o pane si no tiene).</summary>
    public IReadOnlyDictionary<string, SessionTopicLink> Links => _rows.ToDictionary(l => l.Key, StringComparer.Ordinal);

    public Task<IReadOnlyList<SessionTopicLink>> ListAsync(string channel, string chatId, CancellationToken cancellationToken = default) {
        return Task.FromResult<IReadOnlyList<SessionTopicLink>>(_rows.ToList());
    }

    public Task<SessionTopicLink?> FindByThreadAsync(string channel, string chatId, long threadId, CancellationToken cancellationToken = default) {
        return Task.FromResult(_rows.FirstOrDefault(l => l.ThreadId == threadId));
    }

    public Task<SessionTopicLink?> FindBySessionAsync(string channel, string chatId, string terminalId, string paneId, CancellationToken cancellationToken = default) {
        var link = (terminalId.Length > 0 ? _rows.FirstOrDefault(l => l.TerminalId == terminalId) : null)
            ?? _rows.FirstOrDefault(l => l.TerminalId.Length == 0 && l.PaneId == paneId);
        return Task.FromResult(link);
    }

    public Task SaveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default) {
        var index = link.TerminalId.Length > 0 ? _rows.FindIndex(l => l.TerminalId == link.TerminalId) : -1;
        if(index < 0) {
            index = _rows.FindIndex(l => l.ThreadId == link.ThreadId);
        }

        if(index < 0) {
            index = _rows.FindIndex(l => l.TerminalId.Length == 0 && l.PaneId == link.PaneId);
        }

        if(index < 0) {
            _rows.Add(link);
        } else {
            _rows[index] = link;
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(string channel, string chatId, SessionTopicLink link, CancellationToken cancellationToken = default) {
        _rows.RemoveAll(l => l.ThreadId == link.ThreadId);
        return Task.CompletedTask;
    }
}

internal sealed class FakeTopicGateway : IChatTopicGateway {
    public const string WorkingIconId = "5001";
    public const string BlockedIconId = "5002";
    public const string DoneIconId = "5003";
    public const string IdleIconId = "5004";

    /// <summary>Telegram manda algunos emoji con el selector de variación U+FE0F.</summary>
    private static readonly string _vs16 = char.ConvertFromUtf32(0xFE0F);

    private long _nextThreadId = 100;

    public List<string> Calls { get; } = [];
    public HashSet<long> Deleted { get; } = [];
    public bool FailCreates { get; set; }

    public Dictionary<string, string> Icons { get; } = new() {
        ["⚡" + _vs16] = WorkingIconId,
        ["❗" + _vs16] = BlockedIconId,
        ["✅"] = DoneIconId,
        ["💬"] = IdleIconId
    };

    public int IconListRequests { get; private set; }
    public bool FailIconList { get; set; }
    public bool TimeOutIconList { get; set; }
    public HashSet<long> FailIcons { get; } = [];
    public HashSet<long> TimeOutIcons { get; } = [];
    public bool DeferIcons { get; set; }
    public List<long> IconAttempts { get; } = [];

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

    public Task<IReadOnlyDictionary<string, string>> GetTopicIconsAsync(CancellationToken cancellationToken = default) {
        IconListRequests++;
        if(TimeOutIconList) {
            throw new TaskCanceledException("HttpClient.Timeout");
        }

        if(FailIconList) {
            throw new InvalidOperationException("Telegram getForumTopicIconStickers failed (502)");
        }

        return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Icons));
    }

    public Task<bool> SetTopicIconAsync(ChatAddress topic, string iconId, CancellationToken cancellationToken = default) {
        var threadId = topic.ThreadId!.Value;
        cancellationToken.ThrowIfCancellationRequested();
        IconAttempts.Add(threadId);
        ThrowIfDeleted(topic);
        if(TimeOutIcons.Contains(threadId)) {
            throw new TaskCanceledException("HttpClient.Timeout");
        }

        if(FailIcons.Contains(threadId)) {
            throw new InvalidOperationException("Telegram editForumTopic failed (400): not enough rights");
        }

        if(DeferIcons) {
            return Task.FromResult(false);
        }

        Calls.Add($"icon {threadId} {iconId}");
        return Task.FromResult(true);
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
