using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

/// <summary>
/// Ventana deslizante por grupo: Telegram corta (429) a más de ~20 mensajes por minuto en un mismo grupo, y
/// todos los temas del foro cuentan para el mismo grupo. Los chats privados no se frenan acá: no tienen ese
/// tope y así el chat privado se comporta como siempre. Los turnos de un mismo grupo salen en orden de llegada.
/// </summary>
public sealed class TelegramRateLimiter {

    private static readonly TimeSpan GroupWindow = TimeSpan.FromMinutes(1);

    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly Dictionary<string, Queue<DateTimeOffset>> _slots = new(StringComparer.Ordinal);
    private readonly object _lock = new();

    public TelegramRateLimiter(IOptionsMonitor<TelegramOptions> options, TimeProvider timeProvider) {
        _options = options;
        _timeProvider = timeProvider;
    }

    public async Task WaitAsync(string chatId, CancellationToken cancellationToken = default) {
        var delay = Reserve(chatId, _timeProvider.GetUtcNow());
        if(delay > TimeSpan.Zero) {
            await Task.Delay(delay, _timeProvider, cancellationToken);
        }
    }

    /// <summary>Reserva el próximo turno libre del chat y devuelve cuánto esperar desde <paramref name="now"/>.</summary>
    public TimeSpan Reserve(string chatId, DateTimeOffset now) {
        var limit = _options.CurrentValue.GroupMessagesPerMinute;
        if(!IsGroup(chatId) || limit <= 0) {
            return TimeSpan.Zero;
        }

        lock(_lock) {
            if(!_slots.TryGetValue(chatId, out var slots)) {
                slots = new Queue<DateTimeOffset>();
                _slots[chatId] = slots;
            }

            while(slots.Count > 0 && slots.Peek() <= now - GroupWindow) {
                slots.Dequeue();
            }

            // Los turnos se reservan en orden, así que la cola queda ordenada: si ya hay `limit` en la ventana,
            // el próximo libre es cuando sale el más viejo de los últimos `limit`.
            var slot = now;
            if(slots.Count >= limit) {
                slot = Max(slot, slots.ElementAt(slots.Count - limit) + GroupWindow);
            }

            if(slots.Count > 0) {
                slot = Max(slot, slots.Last());
            }

            slots.Enqueue(slot);
            return slot - now;
        }
    }

    private static bool IsGroup(string chatId) {
        return chatId.StartsWith('-');
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) {
        return a >= b ? a : b;
    }
}
