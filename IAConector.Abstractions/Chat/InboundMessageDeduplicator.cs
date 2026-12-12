using IAConector.Abstractions.Chat.Models;

namespace IAConector.Abstractions.Chat;

public sealed class InboundMessageDeduplicator {

    public const int DefaultCapacity = 2048;

    private readonly object _lock = new();
    private readonly Dictionary<string, long> _seen = new(StringComparer.Ordinal);
    private readonly Queue<(string Key, long Sequence)> _order = new();
    private long _sequence;

    public InboundMessageDeduplicator(int capacity = DefaultCapacity) {
        Capacity = Math.Max(1, capacity);
    }

    public int Capacity { get; }

    public bool TryRegister(InboundChatMessage message) {
        var key = KeyOf(message);
        lock(_lock) {
            if(_seen.ContainsKey(key)) {
                return false;
            }

            var sequence = ++_sequence;
            _seen[key] = sequence;
            _order.Enqueue((key, sequence));
            while(_seen.Count > Capacity && _order.TryDequeue(out var oldest)) {
                if(_seen.TryGetValue(oldest.Key, out var current) && current == oldest.Sequence) {
                    _seen.Remove(oldest.Key);
                }
            }

            return true;
        }
    }

    public void Forget(InboundChatMessage message) {
        lock(_lock) {
            _seen.Remove(KeyOf(message));
        }
    }

    private static string KeyOf(InboundChatMessage message) {
        return $"{message.Channel}|{message.ConversationId}|{message.MessageId}";
    }
}
