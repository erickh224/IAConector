using FluentAssertions;
using IAConector.Abstractions.Diagnostics;
using IAConector.Abstractions.LocalControl;

namespace IAConector.Tests.Services;

public class BotHealthTests {

    private static readonly DateTimeOffset Now = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Polling_is_connected_while_the_last_call_to_Telegram_worked() {
        var health = new BotHealth();
        health.SetTelegramMode(TelegramModes.Polling);

        health.Telegram.Connected.Should().BeFalse("nothing reached Telegram yet");
        health.TelegramSucceeded(Now);
        health.Telegram.Should().Be(new TelegramStatusInfo(TelegramModes.Polling, true, Now));
        health.TelegramFailed(Now.AddSeconds(5));
        health.Telegram.Connected.Should().BeFalse();
        health.TelegramSucceeded(Now.AddSeconds(10));
        health.Telegram.Connected.Should().BeTrue();
    }

    [Fact]
    public void Without_polling_the_connection_is_unknown_and_a_mode_change_forgets_old_contacts() {
        var health = new BotHealth();
        health.SetTelegramMode(TelegramModes.Polling);
        health.TelegramSucceeded(Now);

        health.SetTelegramMode(TelegramModes.Webhook);

        health.Telegram.Should().Be(new TelegramStatusInfo(TelegramModes.Webhook, null, null));
    }

    [Fact]
    public void The_last_error_keeps_only_a_short_first_line() {
        var health = new BotHealth();

        health.RecordError(Now, "No pude leer herdr\r\n   at Foo.Bar()");
        health.LastError.Should().Be(new LastErrorInfo(Now, "No pude leer herdr"));

        health.RecordError(Now, new string('x', 500));
        health.LastError!.Summary.Should().HaveLength(BotHealth.MaxErrorSummaryLength).And.EndWith("…");
    }
}
