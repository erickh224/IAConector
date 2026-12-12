using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Telegram;

/// <summary>
/// Ventana deslizante por grupo: Telegram corta (429) a más de ~20 mensajes por minuto en un mismo grupo, y
/// todos los temas del foro cuentan para el mismo grupo. Los chats privados no se frenan acá: no tienen ese
/// tope y así el chat privado se comporta como siempre. Los turnos de un mismo grupo salen en orden de llegada.
/// </summary>
public sealed class TelegramRateLimiter {

    private static readonly TimeSpan _groupWindow = TimeSpan.FromMinutes(1);

    private readonly IOptionsMonitor<TelegramOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly Dictionary<string, Queue<DateTimeOffset>> _slots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _spareHeldUntil = new(StringComparer.Ordinal);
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
            var slots = Window(chatId, now);

            // Los turnos se reservan en orden, así que la cola queda ordenada: si ya hay `limit` en la ventana,
            // el próximo libre es cuando sale el más viejo de los últimos `limit`.
            var slot = now;
            if(slots.Count >= limit) {
                slot = Max(slot, slots.ElementAt(slots.Count - limit) + _groupWindow);
            }

            if(slots.Count > 0) {
                slot = Max(slot, slots.Last());
            }

            slots.Enqueue(slot);
            return slot - now;
        }
    }

    /// <summary>
    /// Turno para algo cosmético (el ícono de un tema): solo si está libre ya, nadie espera turno y deja al menos la
    /// mitad del cupo del minuto para los mensajes. Nunca espera: si no hay, devuelve false sin reservar nada.
    /// </summary>
    public bool TryReserveSpare(string chatId, DateTimeOffset now) {
        var limit = _options.CurrentValue.GroupMessagesPerMinute;
        if(!IsGroup(chatId) || limit <= 0) {
            return true;
        }

        lock(_lock) {
            if(_spareHeldUntil.TryGetValue(chatId, out var until) && now < until) {
                return false;
            }

            var slots = Window(chatId, now);
            if(slots.Count >= limit / 2 || (slots.Count > 0 && slots.Last() > now)) {
                return false;
            }

            slots.Enqueue(now);
            return true;
        }
    }

    /// <summary>Telegram pidió esperar: lo cosmético no sale en ese chat hasta <paramref name="until"/>.</summary>
    public void HoldSpare(string chatId, DateTimeOffset until) {
        lock(_lock) {
            _spareHeldUntil[chatId] = until;
        }
    }

    private Queue<DateTimeOffset> Window(string chatId, DateTimeOffset now) {
        if(!_slots.TryGetValue(chatId, out var slots)) {
            slots = new Queue<DateTimeOffset>();
            _slots[chatId] = slots;
        }

        while(slots.Count > 0 && slots.Peek() <= now - _groupWindow) {
            slots.Dequeue();
        }

        return slots;
    }

    private static bool IsGroup(string chatId) {
        return chatId.StartsWith('-');
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) {
        return a >= b ? a : b;
    }
}
