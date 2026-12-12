using System.Collections.Concurrent;
using System.Net;
using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Infra;

public class TelegramReactionsAndTypingTests {

    private const string _group = "-1009876543210";
    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(5);

    private readonly ConcurrentQueue<(string ChatId, long? ThreadId)> _typing = new();
    private readonly Mock<ITelegramBotApi> _botApi = new();

    public TelegramReactionsAndTypingTests() {
        _botApi.Setup(x => x.SendChatActionAsync(It.IsAny<string>(), It.IsAny<long?>(), "typing", It.IsAny<CancellationToken>()))
            .Callback((string chatId, long? threadId, string _, CancellationToken _) => _typing.Enqueue((chatId, threadId)))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Reaction_is_sent_as_a_single_emoji_on_the_message() {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"ok":true,"result":true}""");

        var applied = await Api(handler).SetMessageReactionAsync(_group, 77, ChatReactionEmojis.Seen);

        applied.Should().BeTrue();
        handler.LastPath.Should().EndWith("/setMessageReaction");
        handler.LastBody.Should().Contain("\"message_id\":77").And.Contain("\"type\":\"emoji\"").And.Contain("\"chat_id\":\"" + _group + "\"");
    }

    [Fact]
    public async Task Empty_emoji_clears_the_reaction() {
        var handler = new RecordingHandler(HttpStatusCode.OK, """{"ok":true,"result":true}""");

        await Api(handler).SetMessageReactionAsync(_group, 77, null);

        handler.LastBody.Should().Contain("\"reaction\":[]");
    }

    [Fact]
    public async Task Rejected_reaction_returns_false_instead_of_throwing() {
        var handler = new RecordingHandler(HttpStatusCode.BadRequest, """{"ok":false,"description":"Bad Request: REACTION_INVALID"}""");

        var applied = await Api(handler).SetMessageReactionAsync(_group, 77, "🦄");

        applied.Should().BeFalse();
    }

    [Fact]
    public async Task Outbound_client_reacts_on_the_chat_of_a_topic_conversation() {
        _botApi.Setup(x => x.SetMessageReactionAsync(_group, 77, ChatReactionEmojis.Done, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var client = new TelegramOutboundClient(_botApi.Object, Options.Create(new TelegramOptions { Enabled = true }));

        var applied = await client.ReactAsync(_group + ":45", "77", ChatReactionEmojis.Done);

        applied.Should().BeTrue();
    }

    [Fact]
    public async Task Outbound_client_reaction_failure_is_cosmetic() {
        _botApi.Setup(x => x.SetMessageReactionAsync(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("red caída"));
        var client = new TelegramOutboundClient(_botApi.Object, Options.Create(new TelegramOptions { Enabled = true }));

        var applied = await client.ReactAsync(_group, "77", ChatReactionEmojis.Seen);

        applied.Should().BeFalse();
    }

    [Fact]
    public async Task Typing_is_repeated_in_the_topic_until_the_handle_is_released() {
        var keeper = Keeper();

        var handle = keeper.Start(_group + ":45");
        await WaitUntilAsync(() => _typing.Count >= 3);
        handle.Dispose();
        await Task.Delay(100);
        var afterRelease = _typing.Count;
        await Task.Delay(100);

        _typing.Count.Should().Be(afterRelease);
        _typing.Should().OnlyContain(x => x.ChatId == _group && x.ThreadId == 45);
    }

    [Fact]
    public async Task Two_holders_of_the_same_topic_share_one_indicator() {
        var keeper = Keeper(interval: TimeSpan.FromMilliseconds(200));

        var first = keeper.Start(_group + ":45");
        var second = keeper.Start(_group + ":45");
        await WaitUntilAsync(() => _typing.Count >= 1);
        await Task.Delay(50);
        _typing.Count.Should().Be(1);

        first.Dispose();
        await WaitUntilAsync(() => _typing.Count >= 2);
        second.Dispose();
    }

    [Fact]
    public async Task Typing_stops_by_itself_after_the_maximum_duration() {
        var keeper = Keeper(maxDuration: TimeSpan.FromMilliseconds(60));

        using var handle = keeper.Start(_group);
        await Task.Delay(300);
        var count = _typing.Count;
        await Task.Delay(150);

        _typing.Count.Should().Be(count);
    }

    [Fact]
    public async Task Failed_typing_call_does_not_stop_the_loop() {
        var calls = 0;
        _botApi.Setup(x => x.SendChatActionAsync(It.IsAny<string>(), It.IsAny<long?>(), "typing", It.IsAny<CancellationToken>()))
            .Returns(() => Interlocked.Increment(ref calls) == 1 ? throw new HttpRequestException("red caída") : Task.CompletedTask);
        var keeper = Keeper();

        using var handle = keeper.Start(_group);

        await WaitUntilAsync(() => Volatile.Read(ref calls) >= 3);
    }

    [Fact]
    public void Disabled_telegram_does_not_type() {
        var keeper = new TelegramTypingKeeper(_botApi.Object, Monitor(new TelegramOptions { Enabled = false }), TimeProvider.System, NullLogger<TelegramTypingKeeper>.Instance);

        keeper.Start(_group).Dispose();

        _botApi.Verify(x => x.SendChatActionAsync(It.IsAny<string>(), It.IsAny<long?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private TelegramTypingKeeper Keeper(TimeSpan? interval = null, TimeSpan? maxDuration = null) {
        return new TelegramTypingKeeper(_botApi.Object, Monitor(new TelegramOptions { Enabled = true }), TimeProvider.System, NullLogger<TelegramTypingKeeper>.Instance) {
            Interval = interval ?? TimeSpan.FromMilliseconds(10),
            MaxDuration = maxDuration ?? TimeSpan.FromMinutes(1)
        };
    }

    private static IOptionsMonitor<TelegramOptions> Monitor(TelegramOptions options) {
        var monitor = new Mock<IOptionsMonitor<TelegramOptions>>();
        monitor.Setup(x => x.CurrentValue).Returns(options);
        return monitor.Object;
    }

    private static TelegramBotApi Api(RecordingHandler handler) {
        return new TelegramBotApi(new HttpClient(handler), Options.Create(new TelegramOptions { Enabled = true, BotToken = "t" }));
    }

    private static async Task WaitUntilAsync(Func<bool> condition) {
        var until = DateTime.UtcNow + _wait;
        while(!condition()) {
            if(DateTime.UtcNow > until) {
                throw new TimeoutException("La condición no se cumplió a tiempo.");
            }

            await Task.Delay(5);
        }
    }

    private sealed class RecordingHandler(HttpStatusCode status, string body) : HttpMessageHandler {
        public string LastPath { get; private set; } = string.Empty;
        public string LastBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            LastPath = request.RequestUri!.AbsolutePath;
            LastBody = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }
}
