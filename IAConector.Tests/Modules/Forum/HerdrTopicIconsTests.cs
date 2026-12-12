using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace IAConector.Tests.Modules.Forum;

public class HerdrTopicIconsTests {

    private const string _forumChatId = "-1009876543210";
    private static readonly TimeSpan _tick = TimeSpan.FromSeconds(5);

    private readonly FakeTopicGateway _gateway = new();
    private readonly ManualTimeProvider _time = new();
    private readonly TelegramForumOptions _options = new() { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };
    private readonly InMemorySessionTopicMap _topicMap = new();
    private readonly HerdrTopicIcons _sut;

    public HerdrTopicIconsTests() {
        _sut = CreateSut();
    }

    private HerdrTopicIcons CreateSut() {
        var services = new ServiceCollection();
        services.AddSingleton<ISessionTopicMap>(_topicMap);
        var scopes = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new HerdrTopicIcons([_gateway], scopes, new StaticOptions<TelegramForumOptions>(_options), _time, NullLogger<HerdrTopicIcons>.Instance);
    }

    [Fact]
    public async Task First_sight_sets_the_icon_of_every_open_topic_without_waiting() {
        await ApplyAsync(Topic(100, "working"), Topic(101, "blocked"), Topic(102, "done"), Topic(103, "idle"));

        _gateway.Calls.Should().Equal(
            $"icon 100 {FakeTopicGateway.WorkingIconId}",
            $"icon 101 {FakeTopicGateway.BlockedIconId}",
            $"icon 102 {FakeTopicGateway.DoneIconId}",
            $"icon 103 {FakeTopicGateway.IdleIconId}");
    }

    [Fact]
    public async Task After_a_restart_a_working_icon_left_by_the_dead_bot_is_reset_on_the_first_tick() {
        await ApplyAsync(Topic(100, "working"));

        var restarted = CreateSut();
        await restarted.ApplyAsync([Topic(100, "idle")]);

        _gateway.Calls.Should().Equal(
            $"icon 100 {FakeTopicGateway.WorkingIconId}",
            $"icon 100 {FakeTopicGateway.IdleIconId}");
    }

    [Fact]
    public async Task A_session_that_vanishes_while_working_leaves_its_topic_quiet_once() {
        await ApplyAsync(Topic(100, "working"), Topic(101, "working"), Topic(102, "idle"));

        await ApplyAsync(Topic(101, "working"));
        await ApplyAsync(Topic(101, "working"));

        _gateway.Calls.Skip(3).Should().Equal($"icon 100 {FakeTopicGateway.IdleIconId}");
    }

    [Fact]
    public async Task When_the_last_session_vanishes_while_working_its_topic_goes_quiet_too() {
        await ApplyAsync(Topic(100, "working"));

        await ApplyAsync();
        await ApplyAsync();

        _gateway.Calls.Should().Equal(
            $"icon 100 {FakeTopicGateway.WorkingIconId}",
            $"icon 100 {FakeTopicGateway.IdleIconId}");
    }

    [Fact]
    public async Task After_a_restart_an_open_topic_whose_session_vanished_meanwhile_goes_quiet_once() {
        await _topicMap.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w1:p1", 100, "Soportes", SessionTopicState.Open, TerminalId: "term_1"));
        await _topicMap.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w1:p2", 101, "Prueba", SessionTopicState.Open, TerminalId: "term_2"));
        await _topicMap.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w1:p3", 102, "Vieja", SessionTopicState.Closed, TerminalId: "term_3"));

        await ApplyAsync(Topic(101, "working"));
        await ApplyAsync(Topic(101, "working"));

        _gateway.Calls.Should().Equal(
            $"icon 101 {FakeTopicGateway.WorkingIconId}",
            $"icon 100 {FakeTopicGateway.IdleIconId}");
    }

    [Fact]
    public async Task Without_topics_nor_icons_to_fix_telegram_is_not_asked() {
        await ApplyAsync();

        _gateway.IconListRequests.Should().Be(0);
    }

    [Fact]
    public async Task Unchanged_status_does_not_call_telegram_again() {
        await ApplyAsync(Topic(100, "working"));
        await ApplyAsync(Topic(100, "working"));
        await ApplyAsync(Topic(100, "working"));

        _gateway.Calls.Should().ContainSingle();
        _gateway.IconListRequests.Should().Be(1);
    }

    [Fact]
    public async Task Working_and_blocked_are_applied_on_the_next_tick() {
        await ApplyAsync(Topic(100, "idle"));

        await ApplyAsync(Topic(100, "working"));
        await ApplyAsync(Topic(100, "blocked"));

        _gateway.Calls.Should().Equal(
            $"icon 100 {FakeTopicGateway.IdleIconId}",
            $"icon 100 {FakeTopicGateway.WorkingIconId}",
            $"icon 100 {FakeTopicGateway.BlockedIconId}");
    }

    [Fact]
    public async Task Done_is_applied_only_after_holding_for_eight_seconds() {
        await ApplyAsync(Topic(100, "working"));

        await ApplyAsync(Topic(100, "done"));
        await ApplyAsync(Topic(100, "done"));
        _gateway.Calls.Should().ContainSingle();

        await ApplyAsync(Topic(100, "done"));
        _gateway.Calls.Should().Equal($"icon 100 {FakeTopicGateway.WorkingIconId}", $"icon 100 {FakeTopicGateway.DoneIconId}");
    }

    [Fact]
    public async Task A_quick_idle_between_tools_keeps_the_working_icon() {
        await ApplyAsync(Topic(100, "working"));

        await ApplyAsync(Topic(100, "idle"));
        await ApplyAsync(Topic(100, "working"));
        await ApplyAsync(Topic(100, "idle"));
        await ApplyAsync(Topic(100, "working"));

        _gateway.Calls.Should().Equal($"icon 100 {FakeTopicGateway.WorkingIconId}");
    }

    [Fact]
    public async Task Topics_that_are_not_open_are_never_touched() {
        await ApplyAsync(
            Topic(100, "working", SessionTopicState.Closed),
            Topic(101, "working", SessionTopicState.DeletedByUser),
            Topic(102, "working", SessionTopicState.Silenced));

        _gateway.IconAttempts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failing_topic_does_not_stop_the_others_and_is_retried_after_a_minute() {
        _gateway.FailIcons.Add(100);

        await ApplyAsync(Topic(100, "working"), Topic(101, "working"));
        _gateway.Calls.Should().Equal($"icon 101 {FakeTopicGateway.WorkingIconId}");

        _gateway.FailIcons.Clear();
        await ApplyAsync(Topic(100, "working"), Topic(101, "working"));
        _gateway.IconAttempts.Should().Equal(100, 101);

        _time.Advance(TimeSpan.FromMinutes(1));
        await ApplyAsync(Topic(100, "working"), Topic(101, "working"));
        _gateway.Calls.Should().Contain($"icon 100 {FakeTopicGateway.WorkingIconId}");
    }

    [Fact]
    public async Task A_timed_out_topic_does_not_stop_the_others_and_is_retried_after_a_minute() {
        _gateway.TimeOutIcons.Add(100);

        await ApplyAsync(Topic(100, "working"), Topic(101, "working"));
        _gateway.Calls.Should().Equal($"icon 101 {FakeTopicGateway.WorkingIconId}");

        _gateway.TimeOutIcons.Clear();
        await ApplyAsync(Topic(100, "working"), Topic(101, "working"));
        _gateway.IconAttempts.Should().Equal(100, 101);

        _time.Advance(TimeSpan.FromMinutes(1));
        await ApplyAsync(Topic(100, "working"), Topic(101, "working"));
        _gateway.Calls.Should().Contain($"icon 100 {FakeTopicGateway.WorkingIconId}");
    }

    [Fact]
    public async Task A_cancelled_tick_stops_instead_of_counting_as_a_failure() {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var apply = () => _sut.ApplyAsync([Topic(100, "working")], cancellation.Token);

        await apply.Should().ThrowAsync<OperationCanceledException>();
        await ApplyAsync(Topic(100, "working"));
        _gateway.Calls.Should().Equal($"icon 100 {FakeTopicGateway.WorkingIconId}");
    }

    [Fact]
    public async Task A_topic_deleted_by_hand_is_not_tried_again() {
        _gateway.Deleted.Add(100);

        await ApplyAsync(Topic(100, "working"));
        _time.Advance(TimeSpan.FromMinutes(5));
        await ApplyAsync(Topic(100, "blocked"));

        _gateway.IconAttempts.Should().Equal(100);
    }

    [Fact]
    public async Task An_icon_left_for_later_by_the_rate_limit_is_retried_on_the_next_tick() {
        _gateway.DeferIcons = true;
        await ApplyAsync(Topic(100, "working"));
        _gateway.Calls.Should().BeEmpty();

        _gateway.DeferIcons = false;
        await ApplyAsync(Topic(100, "working"));

        _gateway.Calls.Should().Equal($"icon 100 {FakeTopicGateway.WorkingIconId}");
    }

    [Fact]
    public async Task Unknown_status_shows_as_idle() {
        await ApplyAsync(Topic(100, "unknown"));

        _gateway.Calls.Should().Equal($"icon 100 {FakeTopicGateway.IdleIconId}");
    }

    [Fact]
    public async Task A_numeric_value_is_used_as_the_icon_id_without_asking_telegram() {
        _options.TopicStatusIcons = new TopicStatusIconOptions { Working = "5368324170671202286", Blocked = "", Done = "", Idle = "" };

        await ApplyAsync(Topic(100, "working"), Topic(101, "done"));

        _gateway.Calls.Should().Equal("icon 100 5368324170671202286");
        _gateway.IconListRequests.Should().Be(0);
    }

    [Fact]
    public async Task An_empty_value_keeps_the_last_icon_applied() {
        _options.TopicStatusIcons.Done = "";
        await ApplyAsync(Topic(100, "working"));

        await ApplyAsync(Topic(100, "done"));
        await ApplyAsync(Topic(100, "done"));
        await ApplyAsync(Topic(100, "done"));

        _gateway.Calls.Should().Equal($"icon 100 {FakeTopicGateway.WorkingIconId}");
    }

    [Fact]
    public async Task An_emoji_telegram_does_not_offer_leaves_that_status_alone() {
        _options.TopicStatusIcons.Working = "🦖";

        await ApplyAsync(Topic(100, "working"), Topic(101, "done"));

        _gateway.Calls.Should().Equal($"icon 101 {FakeTopicGateway.DoneIconId}");
    }

    [Fact]
    public async Task If_telegram_cannot_list_its_icons_it_is_asked_again_five_minutes_later() {
        _gateway.FailIconList = true;
        await ApplyAsync(Topic(100, "working"));
        await ApplyAsync(Topic(100, "working"));
        _gateway.IconListRequests.Should().Be(1);

        _gateway.FailIconList = false;
        _time.Advance(TimeSpan.FromMinutes(5));
        await ApplyAsync(Topic(100, "working"));

        _gateway.IconListRequests.Should().Be(2);
        _gateway.Calls.Should().Equal($"icon 100 {FakeTopicGateway.WorkingIconId}");
    }

    [Fact]
    public async Task If_listing_telegram_icons_times_out_it_is_asked_again_five_minutes_later() {
        _gateway.TimeOutIconList = true;
        await ApplyAsync(Topic(100, "working"));
        await ApplyAsync(Topic(100, "working"));
        _gateway.IconListRequests.Should().Be(1);

        _gateway.TimeOutIconList = false;
        _time.Advance(TimeSpan.FromMinutes(5));
        await ApplyAsync(Topic(100, "working"));

        _gateway.Calls.Should().Equal($"icon 100 {FakeTopicGateway.WorkingIconId}");
    }

    [Fact]
    public async Task Disabled_icons_or_private_mode_touch_nothing() {
        _options.TopicStatusIcons.Enabled = false;
        await ApplyAsync(Topic(100, "working"));

        _options.TopicStatusIcons.Enabled = true;
        _options.Mode = TelegramMode.Private;
        await ApplyAsync(Topic(100, "working"));

        _gateway.IconAttempts.Should().BeEmpty();
        _gateway.IconListRequests.Should().Be(0);
    }

    private async Task ApplyAsync(params HerdrSessionTopic[] topics) {
        await _sut.ApplyAsync(topics);
        _time.Advance(_tick);
    }

    private static HerdrSessionTopic Topic(long threadId, string status, SessionTopicState state = SessionTopicState.Open) {
        var paneId = $"w1:p{threadId}";
        var agent = new HerdrAgent(paneId, "w1", "w1:t1", "claude", status, "Claude Code", @"C:\src", false, TerminalId: $"term_{threadId}");
        return new HerdrSessionTopic(new HerdrSession(1, agent, "Soportes"), new SessionTopicLink(paneId, threadId, "w1 · Soportes", state, TerminalId: agent.TerminalId));
    }
}
