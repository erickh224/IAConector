using IAConector.Abstractions.Chat;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

/// <summary>
/// "escribiendo…" sostenido: Telegram lo borra a los ~5 s, así que se repite cada <see cref="Interval"/> mientras haya
/// algún handle vivo para esa conversación. El tope <see cref="MaxDuration"/> evita que un handle olvidado deje el
/// indicador prendido para siempre. Cosmético: un envío que falla se registra y el loop sigue.
/// </summary>
public sealed class TelegramTypingKeeper : IChatTypingKeeper {

    private const string TypingAction = "typing";

    private readonly ITelegramBotApi _botApi;
    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TelegramTypingKeeper> _logger;
    private readonly object _lock = new();
    private readonly Dictionary<string, Loop> _loops = new(StringComparer.Ordinal);

    public TelegramTypingKeeper(ITelegramBotApi botApi, IOptionsMonitor<TelegramOptions> options, TimeProvider timeProvider, ILogger<TelegramTypingKeeper> logger) {
        _botApi = botApi;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public ChatChannel Channel => ChatChannel.Telegram;

    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(4);

    public TimeSpan MaxDuration { get; init; } = TimeSpan.FromMinutes(30);

    public IDisposable Start(string conversationId) {
        if(!_options.CurrentValue.Enabled) {
            return NoopHandle.Instance;
        }

        var address = ChatAddress.Parse(conversationId);
        var key = address.ToString();
        lock(_lock) {
            if(!_loops.TryGetValue(key, out var loop)) {
                loop = new Loop(key);
                _loops[key] = loop;
                _ = RunAsync(address, loop);
            }

            loop.Holders++;
            return new Handle(this, loop);
        }
    }

    private void Release(Loop loop) {
        lock(_lock) {
            loop.Holders--;
            if(loop.Holders > 0) {
                return;
            }

            RemoveIfCurrent(loop);
        }

        loop.Cancellation.Cancel();
    }

    private async Task RunAsync(ChatAddress address, Loop loop) {
        await Task.Yield();
        var token = loop.Cancellation.Token;
        var deadline = _timeProvider.GetUtcNow() + MaxDuration;
        try {
            while(!token.IsCancellationRequested && _timeProvider.GetUtcNow() < deadline) {
                try {
                    await _botApi.SendChatActionAsync(address.ChatId, address.ThreadId, TypingAction, token);
                } catch(OperationCanceledException) when(token.IsCancellationRequested) {
                    return;
                } catch(Exception ex) {
                    _logger.LogDebug(ex, "No se pudo mandar \"escribiendo…\" a {Conversation}.", loop.Key);
                }

                await Task.Delay(Interval, _timeProvider, token);
            }
        } catch(OperationCanceledException) when(token.IsCancellationRequested) {
        } finally {
            lock(_lock) {
                RemoveIfCurrent(loop);
            }
        }
    }

    private void RemoveIfCurrent(Loop loop) {
        if(_loops.TryGetValue(loop.Key, out var current) && ReferenceEquals(current, loop)) {
            _loops.Remove(loop.Key);
        }
    }

    private sealed class Loop(string key) {
        public string Key { get; } = key;
        public int Holders { get; set; }
        public CancellationTokenSource Cancellation { get; } = new();
    }

    private sealed class Handle(TelegramTypingKeeper owner, Loop loop) : IDisposable {
        private int _disposed;

        public void Dispose() {
            if(Interlocked.Exchange(ref _disposed, 1) == 0) {
                owner.Release(loop);
            }
        }
    }

    private sealed class NoopHandle : IDisposable {
        public static readonly NoopHandle Instance = new();

        public void Dispose() {
        }
    }
}
