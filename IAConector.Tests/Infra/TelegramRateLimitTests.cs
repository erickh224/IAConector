using System.Net;
using System.Text.Json;
using FluentAssertions;
using IAConector.Tests.Modules.Forum;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Infra;

public class TelegramRateLimitTests {

    private const string Group = "-1009876543210";
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private readonly TelegramOptions _options = new() { Enabled = true, BotToken = "t", GroupMessagesPerMinute = 20, MaxRateLimitRetries = 3, MaxRateLimitWaitSeconds = 60 };

    [Fact]
    public void Group_gets_twenty_messages_a_minute_then_waits_for_the_window() {
        var limiter = Limiter();

        var delays = Enumerable.Range(0, 20).Select(_ => limiter.Reserve(Group, T0)).ToList();
        var twentyFirst = limiter.Reserve(Group, T0.AddSeconds(10));

        delays.Should().OnlyContain(d => d == TimeSpan.Zero);
        twentyFirst.Should().Be(TimeSpan.FromSeconds(50));
    }

    [Fact]
    public void Window_slides_so_old_messages_stop_counting() {
        var limiter = Limiter();
        for(var i = 0; i < 20; i++) {
            limiter.Reserve(Group, T0);
        }

        limiter.Reserve(Group, T0.AddSeconds(61)).Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Topics_of_one_group_share_its_limit_but_other_groups_do_not() {
        var limiter = Limiter();
        for(var i = 0; i < 20; i++) {
            limiter.Reserve(Group, T0);
        }

        limiter.Reserve("-1001111111111", T0).Should().Be(TimeSpan.Zero);
        limiter.Reserve(Group, T0).Should().BeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public void Private_chats_are_never_held_back() {
        var limiter = Limiter();

        Enumerable.Range(0, 50).Select(_ => limiter.Reserve("1892937983", T0)).Should().OnlyContain(d => d == TimeSpan.Zero);
    }

    [Fact]
    public async Task Bot_api_turns_a_429_into_a_typed_exception_with_retry_after() {
        var api = new TelegramBotApi(new HttpClient(new StaticHandler(HttpStatusCode.TooManyRequests, """{"ok":false,"error_code":429,"description":"Too Many Requests: retry after 7","parameters":{"retry_after":7}}""")),
            Microsoft.Extensions.Options.Options.Create(_options));

        var act = () => api.SendTextAsync(Group, 45, "hola", null);

        (await act.Should().ThrowAsync<TelegramRateLimitedException>()).Which.RetryAfter.Should().Be(TimeSpan.FromSeconds(7));
    }

    [Fact]
    public async Task Decorator_waits_retry_after_and_retries_the_send() {
        var inner = new Mock<ITelegramBotApi>();
        inner.SetupSequence(x => x.SendTextAsync(Group, 45, "hola", null, null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TelegramRateLimitedException("sendMessage", TimeSpan.FromMilliseconds(10), "{}"))
            .Returns(Task.CompletedTask);

        await Decorator(inner.Object).SendTextAsync(Group, 45, "hola", null);

        inner.Verify(x => x.SendTextAsync(Group, 45, "hola", null, null, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Decorator_gives_up_when_telegram_asks_for_too_long_a_wait() {
        var inner = new Mock<ITelegramBotApi>();
        inner.Setup(x => x.SendTextAsync(Group, null, "hola", null, null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TelegramRateLimitedException("sendMessage", TimeSpan.FromMinutes(5), "{}"));

        var act = () => Decorator(inner.Object).SendTextAsync(Group, null, "hola", null);

        await act.Should().ThrowAsync<TelegramRateLimitedException>();
        inner.Verify(x => x.SendTextAsync(Group, null, "hola", null, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Decorator_drops_cosmetic_calls_that_hit_a_429() {
        var inner = new Mock<ITelegramBotApi>();
        inner.Setup(x => x.SendChatActionAsync(Group, 45, "typing", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TelegramRateLimitedException("sendChatAction", TimeSpan.FromSeconds(3), "{}"));

        var act = () => Decorator(inner.Object).SendChatActionAsync(Group, 45, "typing");

        await act.Should().NotThrowAsync();
    }

    private TelegramRateLimiter Limiter() {
        return new TelegramRateLimiter(new StaticOptions<TelegramOptions>(_options), TimeProvider.System);
    }

    private RateLimitedTelegramBotApi Decorator(ITelegramBotApi inner) {
        return new RateLimitedTelegramBotApi(inner, Limiter(), new StaticOptions<TelegramOptions>(_options), TimeProvider.System, NullLogger<RateLimitedTelegramBotApi>.Instance);
    }

    private sealed class StaticHandler(HttpStatusCode status, string body) : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
