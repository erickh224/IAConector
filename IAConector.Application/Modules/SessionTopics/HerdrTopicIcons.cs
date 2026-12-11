using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Application.Modules.SessionTopics;

/// <summary>
/// Muestra el estado del agente como ícono de su tema (<see cref="TopicStatusIconOptions"/>): trabajando ⚡,
/// esperando ❗, terminó ✅, quieto 💬.
/// <list type="bullet">
/// <item>Trabajando y esperando se aplican en el ciclo; terminó y quieto, cuando el estado se sostuvo
/// <see cref="HerdrAgentStatus.SettleTime"/>, para que el idle de un instante entre herramientas no le quite el ⚡.</item>
/// <item>Solo se llama a Telegram si el ícono cambia. Lo aplicado se recuerda en memoria por tema: tras reiniciar,
/// el primer ciclo lo pone una vez, sin esperar.</item>
/// <item>Solo temas abiertos. Un fallo en un tema se registra, se reintenta al minuto y no frena a los demás.</item>
/// <item>El tema de una sesión que desaparece trabajando o esperando vuelve al ícono de quieto, aunque fuera la última.</item>
/// <item>Tras reiniciar, el tema abierto de una sesión que ya no está (pudo morir trabajando con el bot apagado) pasa a
/// quieto una vez: nada más lo corregiría antes de que se cierre.</item>
/// </list>
/// </summary>
internal sealed class HerdrTopicIcons {

    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RetryIconListAfterFailure = TimeSpan.FromMinutes(5);
    private static readonly string VariationSelector = char.ConvertFromUtf32(0xFE0F);

    private readonly IEnumerable<IChatTopicGateway> _gateways;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptionsMonitor<TelegramForumOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HerdrTopicIcons> _logger;
    private readonly Dictionary<long, string> _applied = [];
    private readonly Dictionary<long, (string IconId, DateTimeOffset Since)> _pending = [];
    private readonly Dictionary<long, DateTimeOffset> _failedAt = [];
    private readonly HashSet<long> _gone = [];
    private readonly HashSet<long> _orphans = [];
    private bool _orphansListed;
    private readonly HashSet<string> _reportedUnavailable = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, string>? _chatIcons;
    private DateTimeOffset _nextIconListAttempt = DateTimeOffset.MinValue;

    public HerdrTopicIcons(
        IEnumerable<IChatTopicGateway> gateways,
        IServiceScopeFactory scopeFactory,
        IOptionsMonitor<TelegramForumOptions> options,
        TimeProvider timeProvider,
        ILogger<HerdrTopicIcons> logger) {
        _gateways = gateways;
        _scopeFactory = scopeFactory;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task ApplyAsync(IReadOnlyList<HerdrSessionTopic> topics, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        var gateway = _gateways.FirstOrDefault(g => g.Channel == ChatChannel.Telegram);
        if(!options.IsForumEnabled || !options.TopicStatusIcons.Enabled || gateway == null) {
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var chatId = options.ForumChatId.Trim();
        var present = topics.Select(t => t.Topic.ThreadId).ToHashSet();
        await ListOrphansOnceAsync(chatId, present, cancellationToken);
        _orphans.RemoveWhere(t => present.Contains(t) || _gone.Contains(t) || _applied.ContainsKey(t));
        if(topics.Count == 0 && _orphans.Count == 0 && _applied.Keys.All(_gone.Contains)) {
            return;
        }

        var icons = await ResolveIconsAsync(gateway, options.TopicStatusIcons, now, cancellationToken);
        foreach(var (session, topic) in topics) {
            var threadId = topic.ThreadId;
            var status = HerdrAgentStatus.Normalize(session.Agent.Status);
            if(!topic.IsOpen || _gone.Contains(threadId) || !icons.TryGetValue(status, out var iconId)) {
                _pending.Remove(threadId);
                continue;
            }

            if(IsDue(threadId, status, iconId, now) && !FailedRecently(threadId, now)) {
                await SetAsync(gateway, new ChatAddress(chatId, threadId), iconId, now, cancellationToken);
            }
        }

        foreach(var threadId in _pending.Keys.Where(t => !present.Contains(t)).ToList()) {
            _pending.Remove(threadId);
        }

        await QuietVanishedAsync(gateway, chatId, present, icons, now, cancellationToken);
    }

    /// <summary>
    /// Una sesión que desaparece trabajando o esperando no deja su tema con ⚡ o ❗ para siempre: se le pone el ícono de
    /// quieto una vez. Lo mismo con los temas sin sesión que había al reiniciar, cuyo ícono no se conoce.
    /// </summary>
    private async Task QuietVanishedAsync(IChatTopicGateway gateway, string chatId, IReadOnlySet<long> present, IReadOnlyDictionary<string, string> icons, DateTimeOffset now, CancellationToken cancellationToken) {
        if(!icons.TryGetValue(HerdrAgentStatus.Idle, out var idleIcon)) {
            return;
        }

        var busyIcons = new[] { HerdrAgentStatus.Working, HerdrAgentStatus.Blocked }.Where(icons.ContainsKey).Select(status => icons[status]).ToHashSet(StringComparer.Ordinal);
        var vanished = _applied
            .Where(a => !present.Contains(a.Key) && busyIcons.Contains(a.Value) && !_gone.Contains(a.Key))
            .Select(a => a.Key)
            .Concat(_orphans)
            .ToList();
        foreach(var threadId in vanished.Where(t => !FailedRecently(t, now))) {
            await SetAsync(gateway, new ChatAddress(chatId, threadId), idleIcon, now, cancellationToken);
        }
    }

    /// <summary>Al primer ciclo, los temas abiertos sin sesión viva; si la base falla, se reintenta en el siguiente.</summary>
    private async Task ListOrphansOnceAsync(string chatId, IReadOnlySet<long> present, CancellationToken cancellationToken) {
        if(_orphansListed) {
            return;
        }

        try {
            using var scope = _scopeFactory.CreateScope();
            var map = scope.ServiceProvider.GetService<ISessionTopicMap>();
            var links = map == null ? [] : await map.ListAsync(ChatChannel.Telegram.ToString(), chatId, cancellationToken);
            _orphans.UnionWith(links.Where(l => l.IsOpen && !present.Contains(l.ThreadId)).Select(l => l.ThreadId));
            _orphansListed = true;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _logger.LogDebug("No pude leer los temas para dejar quietos los de sesiones que ya no están: {Error}", ex.Message);
        }
    }

    private bool IsDue(long threadId, string status, string iconId, DateTimeOffset now) {
        if(!_applied.TryGetValue(threadId, out var applied)) {
            return true;
        }

        if(applied == iconId) {
            _pending.Remove(threadId);
            return false;
        }

        var pending = _pending[threadId] = _pending.TryGetValue(threadId, out var waiting) && waiting.IconId == iconId ? waiting : (iconId, now);
        return HerdrAgentStatus.IsBusy(status) || now - pending.Since >= HerdrAgentStatus.SettleTime;
    }

    private bool FailedRecently(long threadId, DateTimeOffset now) {
        return _failedAt.TryGetValue(threadId, out var failedAt) && now - failedAt < RetryAfterFailure;
    }

    private async Task SetAsync(IChatTopicGateway gateway, ChatAddress topic, string iconId, DateTimeOffset now, CancellationToken cancellationToken) {
        var threadId = topic.ThreadId!.Value;
        try {
            if(await gateway.SetTopicIconAsync(topic, iconId, cancellationToken)) {
                _applied[threadId] = iconId;
                _pending.Remove(threadId);
                _failedAt.Remove(threadId);
            }
        } catch(ChatTopicNotFoundException) {
            _gone.Add(threadId);
            _logger.LogInformation("El tema {ThreadId} ya no existe: no se le cambia más el ícono.", threadId);
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _failedAt[threadId] = now;
            _logger.LogWarning(ex, "No se pudo cambiar el ícono del tema {ThreadId}; se reintenta en un minuto.", threadId);
        }
    }

    /// <summary>Estado → id del ícono. Un valor numérico ya es el id; un emoji se busca entre los íconos que ofrece el chat.</summary>
    private async Task<IReadOnlyDictionary<string, string>> ResolveIconsAsync(IChatTopicGateway gateway, TopicStatusIconOptions options, DateTimeOffset now, CancellationToken cancellationToken) {
        var configured = new Dictionary<string, string?> {
            [HerdrAgentStatus.Working] = options.Working,
            [HerdrAgentStatus.Blocked] = options.Blocked,
            [HerdrAgentStatus.Done] = options.Done,
            [HerdrAgentStatus.Idle] = options.Idle
        };

        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach(var (status, value) in configured) {
            var icon = value?.Trim() ?? string.Empty;
            if(icon.Length == 0) {
                continue;
            }

            if(icon.All(char.IsAsciiDigit)) {
                resolved[status] = icon;
                continue;
            }

            var chatIcons = await ChatIconsAsync(gateway, now, cancellationToken);
            if(chatIcons == null) {
                continue;
            }

            if(chatIcons.TryGetValue(WithoutVariationSelector(icon), out var iconId)) {
                resolved[status] = iconId;
            } else if(_reportedUnavailable.Add(icon)) {
                _logger.LogWarning("Telegram no ofrece {Icon} como ícono de tema: el estado {Status} no cambia el ícono.", icon, status);
            }
        }

        return resolved;
    }

    private async Task<IReadOnlyDictionary<string, string>?> ChatIconsAsync(IChatTopicGateway gateway, DateTimeOffset now, CancellationToken cancellationToken) {
        if(_chatIcons != null || now < _nextIconListAttempt) {
            return _chatIcons;
        }

        try {
            var icons = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach(var (emoji, iconId) in await gateway.GetTopicIconsAsync(cancellationToken)) {
                icons.TryAdd(WithoutVariationSelector(emoji), iconId);
            }

            _chatIcons = icons;
        } catch(Exception ex) when(!cancellationToken.IsCancellationRequested) {
            _nextIconListAttempt = now + RetryIconListAfterFailure;
            _logger.LogWarning(ex, "No se pudo leer los íconos de tema que ofrece Telegram; se reintenta en 5 minutos.");
        }

        return _chatIcons;
    }

    /// <summary>Telegram manda algunos emoji con U+FE0F y otros sin él: se comparan sin.</summary>
    private static string WithoutVariationSelector(string emoji) {
        return emoji.Replace(VariationSelector, string.Empty, StringComparison.Ordinal);
    }
}
