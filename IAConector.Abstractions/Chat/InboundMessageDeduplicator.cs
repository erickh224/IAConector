using IAConector.Abstractions.Chat.Models;

namespace IAConector.Abstractions.Chat;

/// <summary>
/// Recuerda los últimos mensajes entrantes (canal, conversación y message_id) para procesar cada uno una sola vez
/// aunque el canal lo reentregue: un webhook reintentado o un lote de getUpdates que vuelve tras una caída.
/// Acotado: pasado <see cref="Capacity"/> se olvida el más viejo.
/// </summary>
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

    /// <summary>True la primera vez que se ve el mensaje; false si ya pasó por acá.</summary>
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

    /// <summary>Lo olvida, para que un reintento del mismo mensaje sí pase (cuando no se pudo encolar).</summary>
    public void Forget(InboundChatMessage message) {
        lock(_lock) {
            _seen.Remove(KeyOf(message));
        }
    }

    private static string KeyOf(InboundChatMessage message) {
        return $"{message.Channel}|{message.ConversationId}|{message.MessageId}";
    }
}
