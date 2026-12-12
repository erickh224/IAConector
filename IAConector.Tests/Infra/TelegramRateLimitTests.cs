using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using IAConector.Tests.Modules.Forum;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Infra;

public class TelegramRateLimitTests {

    private const string _group = "-1009876543210";
    private static readonly DateTimeOffset _t0 = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TelegramOptions _options = new() { Enabled = true, BotToken = "t", GroupMessagesPerMinute = 20, MaxRateLimitRetries = 3, MaxRateLimitWaitSeconds = 60 };

    [Fact]
    public void Group_gets_twenty_messages_a_minute_then_waits_for_the_window() {
        var limiter = Limiter();

        var delays = Enumerable.Range(0, 20).Select(_ => limiter.Reserve(_group, _t0)).ToList();
        var twentyFirst = limiter.Reserve(_group, _t0.AddSeconds(10));

        delays.Should().OnlyContain(d => d == TimeSpan.Zero);
        twentyFirst.Should().Be(TimeSpan.FromSeconds(50));
    }

    [Fact]
    public void Window_slides_so_old_messages_stop_counting() {
        var limiter = Limiter();
        for(var i = 0; i < 20; i++) {
            limiter.Reserve(_group, _t0);
        }

        limiter.Reserve(_group, _t0.AddSeconds(61)).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Topics_of_one_group_share_its_limit_but_other_groups_do_not() {
        var limiter = Limiter();
        for(var i = 0; i < 20; i++) {
            limiter.Reserve(_group, _t0);
        }

        limiter.Reserve("-1001111111111", _t0).Should().Be(TimeSpan.Zero);
        limiter.Reserve(_group, _t0).Should().BeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public void Private_chats_are_never_held_back() {
        var limiter = Limiter();

        Enumerable.Range(0, 50).Select(_ => limiter.Reserve("1892937983", _t0)).Should().OnlyContain(d => d == TimeSpan.Zero);
    }

    [Fact]
    public async Task Bot_api_turns_a_429_into_a_typed_exception_with_retry_after() {
        var api = new TelegramBotApi(new HttpClient(new StaticHandler(HttpStatusCode.TooManyRequests, """{"ok":false,"error_code":429,"description":"Too Many Requests: retry after 7","parameters":{"retry_after":7}}""")),
            Microsoft.Extensions.Options.Options.Create(_options));

        var act = () => api.SendTextAsync(_group, 45, "hola", null);

        (await act.Should().ThrowAsync<TelegramRateLimitedException>()).Which.RetryAfter.Should().Be(TimeSpan.FromSeconds(7));
    }

    [Fact]
    public async Task Decorator_waits_retry_after_and_retries_the_send() {
        var inner = new Mock<ITelegramBotApi>();
        inner.SetupSequence(x => x.SendTextAsync(_group, 45, "hola", null, null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TelegramRateLimitedException("sendMessage", TimeSpan.FromMilliseconds(10), "{}"))
            .Returns(Task.CompletedTask);

        await Decorator(inner.Object).SendTextAsync(_group, 45, "hola", null);

        inner.Verify(x => x.SendTextAsync(_group, 45, "hola", null, null, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Decorator_gives_up_when_telegram_asks_for_too_long_a_wait() {
        var inner = new Mock<ITelegramBotApi>();
        inner.Setup(x => x.SendTextAsync(_group, null, "hola", null, null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TelegramRateLimitedException("sendMessage", TimeSpan.FromMinutes(5), "{}"));

        var act = () => Decorator(inner.Object).SendTextAsync(_group, null, "hola", null);

        await act.Should().ThrowAsync<TelegramRateLimitedException>();
        inner.Verify(x => x.SendTextAsync(_group, null, "hola", null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Decorator_drops_cosmetic_calls_that_hit_a_429() {
        var inner = new Mock<ITelegramBotApi>();
        inner.Setup(x => x.SendChatActionAsync(_group, 45, "typing", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TelegramRateLimitedException("sendChatAction", TimeSpan.FromSeconds(3), "{}"));

        var act = () => Decorator(inner.Object).SendChatActionAsync(_group, 45, "typing");

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public void Topic_icons_take_a_free_turn_only_while_half_of_the_minute_is_left_for_messages() {
        var limiter = Limiter();
        for(var i = 0; i < 9; i++) {
            limiter.Reserve(_group, _t0);
        }

        limiter.TryReserveSpare(_group, _t0).Should().BeTrue();
        limiter.TryReserveSpare(_group, _t0).Should().BeFalse();
        limiter.TryReserveSpare(_group, _t0.AddSeconds(61)).Should().BeTrue();
    }

    [Fact]
    public void Topic_icons_never_jump_ahead_of_a_message_waiting_for_its_turn() {
        var limiter = Limiter();
        limiter.Reserve(_group, _t0);
        limiter.Reserve(_group, _t0.AddSeconds(30));

        limiter.TryReserveSpare(_group, _t0.AddSeconds(10)).Should().BeFalse();
    }

    [Fact]
    public void Topic_icons_wait_out_a_429_and_private_chats_are_never_held_back() {
        var limiter = Limiter();
        limiter.HoldSpare(_group, _t0.AddSeconds(30));

        limiter.TryReserveSpare(_group, _t0.AddSeconds(29)).Should().BeFalse();
        limiter.TryReserveSpare(_group, _t0.AddSeconds(30)).Should().BeTrue();
        limiter.TryReserveSpare("1892937983", _t0).Should().BeTrue();
    }

    [Fact]
    public async Task Decorator_leaves_a_topic_icon_for_later_on_a_429_without_retrying() {
        var inner = new Mock<ITelegramBotApi>();
        inner.Setup(x => x.EditForumTopicIconAsync(_group, 45, "5001", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TelegramRateLimitedException("editForumTopic", TimeSpan.FromSeconds(30), "{}"));
        var limiter = Limiter();
        var decorator = Decorator(inner.Object, limiter);

        var first = await decorator.EditForumTopicIconAsync(_group, 45, "5001");
        var second = await decorator.EditForumTopicIconAsync(_group, 45, "5001");

        first.Should().BeFalse();
        second.Should().BeFalse();
        inner.Verify(x => x.EditForumTopicIconAsync(_group, 45, "5001", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Decorator_skips_a_progress_edit_without_waiting_when_the_group_has_no_spare_turn() {
        var inner = new Mock<ITelegramBotApi>();
        inner.Setup(x => x.TryEditMessageTextAsync(_group, 9, "⏳ Trabajando", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var limiter = Limiter();
        var now = DateTimeOffset.UtcNow;
        for(var i = 0; i < 10; i++) {
            limiter.Reserve(_group, now);
        }

        var edited = await Decorator(inner.Object, limiter).TryEditMessageTextAsync(_group, 9, "⏳ Trabajando").WaitAsync(TimeSpan.FromSeconds(5));
        var sent = await Decorator(inner.Object, limiter).TrySendEditableTextAsync(_group, 45, "⏳ Trabajando").WaitAsync(TimeSpan.FromSeconds(5));

        edited.Should().BeFalse();
        sent.Should().BeNull();
        inner.VerifyNoOtherCalls();
    }

    private TelegramRateLimiter Limiter() {
        return new TelegramRateLimiter(new StaticOptions<TelegramOptions>(_options), TimeProvider.System);
    }

    private RateLimitedTelegramBotApi Decorator(ITelegramBotApi inner, TelegramRateLimiter? limiter = null) {
        return new RateLimitedTelegramBotApi(inner, limiter ?? Limiter(), new StaticOptions<TelegramOptions>(_options), TimeProvider.System, NullLogger<RateLimitedTelegramBotApi>.Instance);
    }

    private sealed class StaticHandler(HttpStatusCode status, string body) : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
