using AwesomeAssertions;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services.Supervision;

public sealed class SupervisorBackoffTests {

    private static readonly TimeSpan _short = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan _long = TimeSpan.FromMinutes(10);

    [Fact]
    public void A_bot_that_ran_for_a_while_comes_back_after_5_seconds() {
        var backoff = new SupervisorBackoff();

        backoff.After(1, _long).Should().Be(new SupervisorWait(SupervisorWaitReason.Exited, TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_bot_that_keeps_dying_right_after_starting_waits_twice_as_long_each_time_up_to_5_minutes() {
        var backoff = new SupervisorBackoff();

        var delays = Enumerable.Range(0, 8).Select(_ => backoff.After(1, _short).Delay.TotalSeconds).ToList();

        delays.Should().Equal(10, 20, 40, 80, 160, 300, 300, 300);
    }

    [Fact]
    public void A_stable_run_resets_the_delay() {
        var backoff = new SupervisorBackoff();
        backoff.After(1, _short);
        backoff.After(1, _short);

        backoff.After(1, SupervisorBackoff.StableRun).Delay.Should().Be(SupervisorBackoff.InitialDelay);
        backoff.After(1, _short).Delay.Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void Another_instance_holding_the_lock_means_standing_by_for_a_minute() {
        var backoff = new SupervisorBackoff();

        var wait = backoff.After(BotExitCodes.AnotherInstance, _short);

        wait.Should().Be(new SupervisorWait(SupervisorWaitReason.AnotherInstance, TimeSpan.FromSeconds(60)));
        backoff.After(1, _short).Delay.Should().Be(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public void An_invalid_configuration_is_retried_only_every_5_minutes() {
        var backoff = new SupervisorBackoff();

        backoff.After(BotExitCodes.InvalidConfiguration, _short).Should().Be(new SupervisorWait(SupervisorWaitReason.InvalidConfiguration, TimeSpan.FromMinutes(5)));
        backoff.After(BotExitCodes.InvalidConfiguration, _long).Delay.Should().Be(TimeSpan.FromMinutes(5));
        backoff.After(1, _short).Delay.Should().Be(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void The_exit_codes_are_the_documented_ones() {
        BotExitCodes.AnotherInstance.Should().Be(3);
        BotExitCodes.InvalidConfiguration.Should().Be(78);
    }
}