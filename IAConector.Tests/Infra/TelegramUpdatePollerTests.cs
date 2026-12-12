using System.Text.Json;
using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Infra;

public sealed class TelegramUpdatePollerTests : IDisposable {

    private const string _botToken = "123456:secret";

    private readonly string _offsetPath = Path.Combine(Path.GetTempPath(), $"iaconector-offset-{Guid.NewGuid():N}");
    private readonly Mock<ITelegramBotApi> _botApi = new();
    private readonly RecordingSink _sink = new();
    private readonly TelegramOptions _options = new() { Enabled = true, UsePolling = true, BotToken = _botToken };

    public void Dispose() {
        File.Delete(_offsetPath);
    }

    [Fact]
    public async Task Message_that_could_not_be_queued_is_not_confirmed_and_stops_the_batch_to_keep_the_order() {
        _sink.FailOnMessageId = "1";
        var poller = Poller();

        var dispatched = await poller.DispatchAsync([MessageUpdate(9, messageId: 0), MessageUpdate(10, messageId: 1), MessageUpdate(11, messageId: 2)], CancellationToken.None);

        dispatched.Should().BeFalse();
        _sink.Messages.Select(m => m.MessageId).Should().Equal("0");
        poller.Offset.Should().Be(10);
        Poller().Offset.Should().Be(10);
    }

    [Fact]
    public async Task Message_queued_on_a_later_attempt_is_handled_once_and_confirmed() {
        _sink.FailOnMessageId = "1";
        var poller = Poller();
        await poller.DispatchAsync([MessageUpdate(10, messageId: 1)], CancellationToken.None);
        _sink.FailOnMessageId = null;

        var dispatched = await poller.DispatchAsync([MessageUpdate(10, messageId: 1), MessageUpdate(11, messageId: 2)], CancellationToken.None);

        dispatched.Should().BeTrue();
        _sink.Messages.Select(m => m.MessageId).Should().Equal("1", "2");
        poller.Offset.Should().Be(12);
        _botApi.Verify(x => x.SendTextAsync(It.IsAny<string>(), It.IsAny<long?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task After_the_last_attempt_the_sender_is_told_in_its_topic_and_the_poller_moves_on() {
        _sink.FailOnMessageId = "7";
        var poller = Poller();
        var update = Json("""{"update_id":50,"message":{"message_id":7,"message_thread_id":42,"is_topic_message":true,"chat":{"id":-1001,"type":"supergroup","is_forum":true},"from":{"id":1001},"text":"hola"}}""");

        for(var attempt = 1; attempt < TelegramUpdatePoller.MaxHandOffAttempts; attempt++) {
            (await poller.DispatchAsync([update], CancellationToken.None)).Should().BeFalse();
            poller.Offset.Should().Be(0);
        }

        (await poller.DispatchAsync([update, MessageUpdate(51, messageId: 8)], CancellationToken.None)).Should().BeTrue();

        poller.Offset.Should().Be(52);
        _sink.Messages.Select(m => m.MessageId).Should().Equal("8");
        _botApi.Verify(x => x.SendTextAsync("-1001", 42, TelegramUpdatePoller.NotProcessedNotice, "7", null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Failure_to_tell_the_sender_does_not_block_the_poller() {
        _sink.FailOnMessageId = "1";
        _botApi.Setup(x => x.SendTextAsync(It.IsAny<string>(), It.IsAny<long?>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("red caída"));
        var poller = Poller();

        for(var attempt = 1; attempt <= TelegramUpdatePoller.MaxHandOffAttempts; attempt++) {
            await poller.DispatchAsync([MessageUpdate(10, messageId: 1)], CancellationToken.None);
        }

        poller.Offset.Should().Be(11);
    }

    [Fact]
    public async Task Callback_that_fails_is_logged_and_skipped() {
        var sink = new Mock<ITelegramUpdateSink>();
        sink.Setup(x => x.OnCallbackAsync(It.IsAny<TelegramCallbackQuery>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("botón roto"));
        var poller = new TelegramUpdatePoller(_botApi.Object, new TelegramUpdateOffsetStore(_offsetPath), sink.Object, Monitor(_options),
            Monitor(new TelegramForumOptions()), TimeProvider.System, NullLogger.Instance);

        var dispatched = await poller.DispatchAsync([Json("""{"update_id":7,"callback_query":{"id":"cb","data":"approval:approve:x","from":{"id":1001},"message":{"message_id":5,"chat":{"id":1001,"type":"private"}}}}""")], CancellationToken.None);

        dispatched.Should().BeTrue();
        poller.Offset.Should().Be(8);
    }

    [Fact]
    public async Task Poll_loop_asks_again_from_the_message_that_could_not_be_queued() {
        using var cts = new CancellationTokenSource();
        var offsets = new List<long>();
        var call = 0;
        _sink.FailOnMessageId = "1";
        _botApi.Setup(x => x.GetUpdatesAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((long offset, int _, CancellationToken token) => {
                offsets.Add(offset);
                call++;
                if(call == 2) {
                    _sink.FailOnMessageId = null;
                }

                return call <= 2
                    ? Task.FromResult<IReadOnlyList<JsonElement>>([MessageUpdate(20, messageId: 1), MessageUpdate(21, messageId: 2)])
                    : Cancel(cts, token);
            });

        var act = () => Poller().RunAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        offsets.Should().Equal(0, 0, 22);
        _sink.Messages.Select(m => m.MessageId).Should().Equal("1", "2");
    }

    [Fact]
    public async Task Offset_is_saved_after_each_update_and_survives_a_restart() {
        await Poller().DispatchAsync([MessageUpdate(41, messageId: 1)], CancellationToken.None);

        var restarted = new TelegramUpdatePoller(_botApi.Object, new TelegramUpdateOffsetStore(_offsetPath), _sink, Monitor(_options),
            Monitor(new TelegramForumOptions()), TimeProvider.System, NullLogger.Instance);

        restarted.Offset.Should().Be(42);
    }

    [Fact]
    public void Offset_saved_for_another_bot_is_ignored() {
        new TelegramUpdateOffsetStore(_offsetPath).Save("999", 500);

        Poller().Offset.Should().Be(0);
    }

    [Fact]
    public void Corrupt_offset_file_starts_from_zero() {
        File.WriteAllText(_offsetPath, "basura");

        Poller().Offset.Should().Be(0);
    }

    [Fact]
    public async Task Hand_off_cut_by_shutdown_does_not_confirm_that_update_nor_the_rest_of_the_batch() {
        using var cts = new CancellationTokenSource();
        _sink.OnMessage = _ => {
            cts.Cancel();
            throw new InvalidOperationException("SaveChanges cortado por el apagado");
        };
        var poller = Poller();

        var act = () => poller.DispatchAsync([MessageUpdate(30, messageId: 1), MessageUpdate(31, messageId: 2), MessageUpdate(32, messageId: 3)], cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _sink.Attempts.Should().Be(1);
        poller.Offset.Should().Be(0);
        Poller().Offset.Should().Be(0);
    }

    [Fact]
    public async Task Cancellation_thrown_by_the_sink_does_not_move_the_saved_offset() {
        using var cts = new CancellationTokenSource();
        var poller = Poller();
        await poller.DispatchAsync([MessageUpdate(30, messageId: 1)], cts.Token);
        _sink.OnMessage = _ => {
            cts.Cancel();
            cts.Token.ThrowIfCancellationRequested();
        };

        var act = () => poller.DispatchAsync([MessageUpdate(31, messageId: 2)], cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        Poller().Offset.Should().Be(31);
    }

    [Fact]
    public void Offset_saved_more_than_a_day_ago_is_discarded() {
        var clock = new ManualTimeProvider();
        new TelegramUpdateOffsetStore(_offsetPath, clock).Save("123456", 812345678);
        clock.Advance(TimeSpan.FromHours(25));

        new TelegramUpdateOffsetStore(_offsetPath, clock).Load("123456").Should().Be(0);
    }

    [Fact]
    public void Offset_saved_less_than_a_day_ago_is_kept() {
        var clock = new ManualTimeProvider();
        new TelegramUpdateOffsetStore(_offsetPath, clock).Save("123456", 812345678);
        clock.Advance(TimeSpan.FromHours(23));

        new TelegramUpdateOffsetStore(_offsetPath, clock).Load("123456").Should().Be(812345678);
    }

    [Fact]
    public void Offset_file_in_the_old_format_without_a_timestamp_starts_from_zero() {
        File.WriteAllText(_offsetPath, "123456 500");

        Poller().Offset.Should().Be(0);
    }

    [Fact]
    public async Task After_a_day_without_updates_the_running_poller_asks_from_zero_and_takes_lower_update_ids() {
        var clock = new ManualTimeProvider();
        var store = new TelegramUpdateOffsetStore(_offsetPath, clock);
        store.Save("123456", 812345678);
        var poller = Poller(store);
        clock.Advance(TimeSpan.FromDays(8));
        using var cts = new CancellationTokenSource();
        var offsets = new List<long>();
        var call = 0;
        _botApi.Setup(x => x.GetUpdatesAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((long offset, int _, CancellationToken token) => {
                offsets.Add(offset);
                return ++call == 1
                    ? Task.FromResult<IReadOnlyList<JsonElement>>([MessageUpdate(23456789, messageId: 1)])
                    : Cancel(cts, token);
            });

        var act = () => poller.RunAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        poller.Offset.Should().Be(23456790);
        offsets.Should().Equal(0, 23456790);
        _sink.Messages.Should().ContainSingle();
        new TelegramUpdateOffsetStore(_offsetPath, clock).Load("123456").Should().Be(23456790);
    }

    [Fact]
    public async Task Callbacks_go_to_the_callback_sink_and_advance_the_offset() {
        var poller = Poller();

        await poller.DispatchAsync([Json("""{"update_id":7,"callback_query":{"id":"cb","data":"approval:approve:x","from":{"id":1001},"message":{"message_id":5,"chat":{"id":1001,"type":"private"}}}}""")], CancellationToken.None);

        _sink.Callbacks.Should().ContainSingle(c => c.Id == "cb");
        poller.Offset.Should().Be(8);
    }

    [Fact]
    public async Task Poll_loop_survives_network_json_and_timeout_errors_and_keeps_the_offset() {
        using var cts = new CancellationTokenSource();
        var offsets = new List<long>();
        var call = 0;
        _botApi.Setup(x => x.GetUpdatesAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((long offset, int _, CancellationToken token) => {
                offsets.Add(offset);
                call++;
                return call switch {
                    1 => throw new HttpRequestException("red caída"),
                    2 => throw new JsonException("no es JSON"),
                    3 => throw new TaskCanceledException("timeout del HttpClient"),
                    4 => Task.FromResult<IReadOnlyList<JsonElement>>([MessageUpdate(20, messageId: 1)]),
                    _ => Cancel(cts, token)
                };
            });

        var act = () => Poller().RunAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _sink.Messages.Should().ContainSingle();
        offsets.Should().Equal(0, 0, 0, 0, 21);
    }

    [Fact]
    public async Task Webhook_removal_is_retried_until_it_works() {
        using var cts = new CancellationTokenSource();
        _botApi.SetupSequence(x => x.DeleteWebhookAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("red caída"))
            .Returns(Task.CompletedTask);
        _botApi.Setup(x => x.GetUpdatesAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns((long _, int _, CancellationToken token) => Cancel(cts, token));

        var act = () => Poller().RunAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _botApi.Verify(x => x.DeleteWebhookAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Poll_loop_returns_when_polling_is_turned_off() {
        _options.UsePolling = false;

        await Poller().RunAsync(CancellationToken.None);

        _botApi.Verify(x => x.GetUpdatesAsync(It.IsAny<long>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(3, 4)]
    [InlineData(20, 30)]
    public void Backoff_grows_and_is_capped(int failures, int expectedSeconds) {
        TelegramUpdatePoller.DefaultBackoff(failures).Should().Be(TimeSpan.FromSeconds(expectedSeconds));
    }

    private TelegramUpdatePoller Poller(TelegramUpdateOffsetStore? store = null) {
        return new TelegramUpdatePoller(_botApi.Object, store ?? new TelegramUpdateOffsetStore(_offsetPath), _sink, Monitor(_options),
            Monitor(new TelegramForumOptions()), TimeProvider.System, NullLogger.Instance) {
            Backoff = _ => TimeSpan.Zero
        };
    }

    private static Task<IReadOnlyList<JsonElement>> Cancel(CancellationTokenSource cts, CancellationToken token) {
        cts.Cancel();
        token.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<JsonElement>>([]);
    }

    private static JsonElement MessageUpdate(long updateId, long messageId) {
        return Json($$$"""{"update_id":{{{updateId}}},"message":{"message_id":{{{messageId}}},"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"hola"}}""");
    }

    private static JsonElement Json(string json) {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static IOptionsMonitor<T> Monitor<T>(T value) {
        var monitor = new Mock<IOptionsMonitor<T>>();
        monitor.Setup(x => x.CurrentValue).Returns(value);
        return monitor.Object;
    }

    private sealed class RecordingSink : ITelegramUpdateSink {
        public List<InboundChatMessage> Messages { get; } = [];
        public List<TelegramCallbackQuery> Callbacks { get; } = [];
        public string? FailOnMessageId { get; set; }
        public Action<InboundChatMessage>? OnMessage { get; set; }
        public int Attempts { get; private set; }

        public Task OnMessageAsync(InboundChatMessage message, CancellationToken cancellationToken) {
            Attempts++;
            OnMessage?.Invoke(message);
            if(message.MessageId == FailOnMessageId) {
                throw new InvalidOperationException("update envenenado");
            }

            Messages.Add(message);
            return Task.CompletedTask;
        }

        public Task OnCallbackAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken) {
            Callbacks.Add(callback);
            return Task.CompletedTask;
        }
    }
}
