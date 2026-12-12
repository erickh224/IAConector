using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace IAConector.Tests.Modules.Forum;

public class HerdrTopicSynchronizerTests {

    private const string _forumChatId = "-1009876543210";

    private readonly InMemorySessionTopicMap _map = new();
    private readonly FakeTopicGateway _gateway = new();
    private readonly TelegramForumOptions _options = new() { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };
    private readonly ManualTimeProvider _time = new();
    private static readonly TimeSpan _tick = TimeSpan.FromSeconds(5);

    private static readonly HerdrSession _soportes = Session(1, "w3:pD", "w3", "Soportes");
    private static readonly HerdrSession _otra = Session(2, "w3:pE", "w3", "Otra");

    [Fact]
    public async Task New_session_gets_a_topic_named_by_workspace_and_tab_without_its_number() {
        await Sut().SyncAsync([Session(7, "w3:pD", "w3", "Soportes")]);

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes");
        _map.Links["w3:pD"].Should().Be(new SessionTopicLink("w3:pD", 100, "w3 · Soportes", SessionTopicState.Open));
    }

    [Fact]
    public async Task Workspace_alias_is_used_when_configured() {
        _options.WorkspaceNames["w2"] = "Garantías";

        await Sut().SyncAsync([Session(1, "w2:p1", "w2", "Fianzas")]);

        _map.Links["w2:p1"].Name.Should().Be("Garantías · Fianzas");
    }

    [Fact]
    public async Task Topic_takes_the_workspace_name_from_herdr() {
        await Sut().SyncAsync([Session(1, "w3:pD", "w3", "Soportes") with { WorkspaceLabel = "Generic" }]);

        _gateway.Calls.Should().Equal("create 100 Generic · Soportes");
    }

    [Fact]
    public async Task Existing_topic_named_by_workspace_id_is_renamed_not_recreated() {
        var sut = Sut();
        await sut.SyncAsync([_soportes]);

        await sut.SyncAsync([_soportes with { WorkspaceLabel = "Generic" }]);

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes", "rename 100 Generic · Soportes");
        _map.Links.Should().ContainSingle().Which.Value.Should().Be(new SessionTopicLink("w3:pD", 100, "Generic · Soportes", SessionTopicState.Open));
    }

    [Fact]
    public async Task When_herdr_cannot_report_the_workspace_name_existing_topics_keep_their_name() {
        var sut = Sut();
        await sut.SyncAsync([_soportes with { WorkspaceLabel = "Generic" }]);

        await sut.SyncAsync([_soportes with { WorkspaceLabel = null }]);

        _gateway.Calls.Should().ContainSingle();
        _map.Links["w3:pD"].Name.Should().Be("Generic · Soportes");
    }

    [Fact]
    public async Task Workspace_without_a_name_in_herdr_falls_back_to_its_id() {
        await Sut().SyncAsync([_soportes with { WorkspaceLabel = "" }, _otra with { WorkspaceLabel = null }]);

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes", "create 101 w3 · Otra");
    }

    [Fact]
    public async Task Same_session_on_the_next_tick_does_nothing() {
        var sut = Sut();
        await sut.SyncAsync([_soportes]);

        await sut.SyncAsync([Session(2, "w3:pD", "w3", "Soportes")]);

        _gateway.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Renamed_tab_renames_the_topic() {
        var sut = Sut();
        await sut.SyncAsync([_soportes]);

        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes PG")]);

        _gateway.Calls.Last().Should().Be("rename 100 w3 · Soportes PG");
        _map.Links["w3:pD"].Name.Should().Be("w3 · Soportes PG");
    }

    [Fact]
    public async Task Closed_session_keeps_its_topic_open_until_it_has_been_missing_for_a_minute() {
        var sut = Sut();
        await sut.SyncAsync([_soportes, _otra]);

        await sut.SyncAsync([_otra]);
        for(var i = 0; i < 11; i++) {
            _time.Advance(_tick);
            await sut.SyncAsync([_otra]);
        }

        _gateway.Calls.Should().NotContain("close 100");
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Open);

        _time.Advance(_tick);
        await sut.SyncAsync([_otra]);
        _gateway.Calls.Should().Contain("close 100");
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Closed);
    }

    [Fact]
    public async Task Without_a_minimum_time_one_missing_cycle_still_is_not_enough() {
        _options.SessionMissingSecondsBeforeClose = 0;
        var sut = Sut();
        await sut.SyncAsync([_soportes, _otra]);

        await sut.SyncAsync([_otra]);
        _gateway.Calls.Should().NotContain("close 100");

        await sut.SyncAsync([_otra]);
        _gateway.Calls.Should().Contain("close 100");
    }

    [Fact]
    public async Task A_session_that_shows_up_again_restarts_the_count() {
        var sut = Sut();
        await sut.SyncAsync([_soportes, _otra]);

        await sut.SyncAsync([_otra]);
        _time.Advance(TimeSpan.FromSeconds(50));
        await sut.SyncAsync([_soportes, _otra]);
        _time.Advance(TimeSpan.FromSeconds(50));
        await sut.SyncAsync([_otra]);
        _time.Advance(TimeSpan.FromSeconds(50));
        await sut.SyncAsync([_otra]);

        _gateway.Calls.Should().NotContain(c => c.StartsWith("close"));
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Open);
    }

    [Fact]
    public async Task Empty_session_lists_never_count_as_a_missing_cycle() {
        var sut = Sut();
        await sut.SyncAsync([_soportes, _otra]);

        await sut.SyncAsync([]);
        _time.Advance(TimeSpan.FromMinutes(5));
        await sut.SyncAsync([]);
        await sut.SyncAsync([_otra]);

        _gateway.Calls.Should().NotContain(c => c.StartsWith("close"));
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Open);
    }

    [Fact]
    public async Task Session_that_comes_back_reopens_the_same_topic() {
        var sut = Sut();
        await sut.SyncAsync([_soportes, _otra]);
        await MissingForAMinuteAsync(sut, _otra);

        await sut.SyncAsync([_soportes, _otra]);

        _gateway.Calls.Last().Should().Be("reopen 100");
        _gateway.Calls.Count(c => c.StartsWith("create")).Should().Be(2);
        _map.Links["w3:pD"].Should().Be(new SessionTopicLink("w3:pD", 100, "w3 · Soportes", SessionTopicState.Open));
    }

    [Fact]
    public async Task Delete_policy_deletes_the_topic_and_a_returning_session_gets_a_new_one() {
        _options.ForumOnSessionClosed = ForumSessionClosedAction.Delete;
        var sut = Sut();
        await sut.SyncAsync([_soportes, _otra]);
        await MissingForAMinuteAsync(sut, _otra);

        _gateway.Calls.Should().Contain("delete 100").And.NotContain(c => c.StartsWith("close"));
        _map.Links.Should().NotContainKey("w3:pD");

        await sut.SyncAsync([_soportes, _otra]);
        _gateway.Calls.Last().Should().Be("create 102 w3 · Soportes");
    }

    [Fact]
    public async Task Closed_topic_deleted_by_hand_is_replaced_when_the_session_comes_back() {
        var sut = Sut();
        await sut.SyncAsync([_soportes, _otra]);
        await MissingForAMinuteAsync(sut, _otra);
        _gateway.Deleted.Add(100);

        await sut.SyncAsync([_soportes, _otra]);

        _gateway.Calls.Last().Should().Be("create 102 w3 · Soportes");
        _map.Links["w3:pD"].Should().Be(new SessionTopicLink("w3:pD", 102, "w3 · Soportes", SessionTopicState.Open));
    }

    [Fact]
    public async Task Topic_deleted_by_hand_is_not_recreated_by_the_cycle() {
        var sut = Sut();
        await sut.SyncAsync([_soportes]);
        _gateway.Deleted.Add(100);

        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes 2")]);
        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes 3")]);

        _gateway.Calls.Should().ContainSingle(c => c.StartsWith("create"));
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.DeletedByUser);
    }

    [Fact]
    public async Task Deleted_topic_is_recreated_once_with_new_activity_and_silenced_if_deleted_again() {
        var sut = Sut();
        await sut.SyncAsync([_soportes]);
        _gateway.Deleted.Add(100);

        var first = await sut.RecoverDeletedTopicAsync(_soportes);
        first.Should().Be(new ChatAddress(_forumChatId, 101));
        _map.Links["w3:pD"].Should().Be(new SessionTopicLink("w3:pD", 101, "w3 · Soportes", SessionTopicState.Open, RecreatedAfterDeletion: true));

        _gateway.Deleted.Add(101);
        var second = await sut.RecoverDeletedTopicAsync(_soportes);
        var third = await sut.RecoverDeletedTopicAsync(_soportes);

        second.Should().BeNull();
        third.Should().BeNull();
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Silenced);
        _gateway.Calls.Count(c => c.StartsWith("create")).Should().Be(2);
    }

    [Fact]
    public async Task Closing_a_session_whose_topic_was_deleted_by_hand_just_forgets_it() {
        var sut = Sut();
        await sut.SyncAsync([_soportes, _otra]);
        await _map.SaveAsync("Telegram", _forumChatId, _map.Links["w3:pD"] with { State = SessionTopicState.Silenced });

        await MissingForAMinuteAsync(sut, _otra);

        _gateway.Calls.Should().NotContain(c => c.StartsWith("close"));
        _map.Links.Should().NotContainKey("w3:pD");
    }

    [Fact]
    public async Task A_failing_topic_does_not_stop_the_others() {
        _gateway.FailCreates = true;

        var act = () => Sut().SyncAsync([_soportes, _otra]);

        await act.Should().NotThrowAsync();
        _map.Links.Should().BeEmpty();
    }

    [Fact]
    public async Task Private_mode_touches_nothing() {
        _options.Mode = TelegramMode.Private;

        await Sut().SyncAsync([_soportes]);

        _gateway.Calls.Should().BeEmpty();
        _map.Links.Should().BeEmpty();
    }

    [Fact]
    public async Task A_recycled_pane_from_another_tab_gets_its_own_topic() {
        var sut = Sut();
        await sut.SyncAsync([_soportes.WithTerminal("term_a"), _otra.WithTerminal("term_b")]);

        var recycled = Session(1, "w3:pD", "w3", "Nueva").WithTerminal("term_c");
        await MissingForAMinuteAsync(sut, recycled, _otra.WithTerminal("term_b"));

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes", "create 101 w3 · Otra", "create 102 w3 · Nueva", "close 100");
        _map.Links["term_c"].ThreadId.Should().Be(102);
        _map.Links["term_a"].State.Should().Be(SessionTopicState.Closed);
    }

    [Fact]
    public async Task A_session_that_moved_to_another_pane_keeps_its_topic() {
        var sut = Sut();
        await sut.SyncAsync([_soportes.WithTerminal("term_a"), _otra.WithTerminal("term_b")]);

        var moved = _soportes.WithTerminal("term_a") with { Agent = _soportes.Agent with { PaneId = "w3:pF", TerminalId = "term_a" } };
        await sut.SyncAsync([moved, _otra.WithTerminal("term_b")]);
        await sut.SyncAsync([moved, _otra.WithTerminal("term_b")]);

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes", "create 101 w3 · Otra");
        _map.Links["term_a"].Should().Be(new SessionTopicLink("w3:pF", 100, "w3 · Soportes", SessionTopicState.Open, TerminalId: "term_a"));
    }

    [Fact]
    public async Task After_restarting_herdr_the_same_pane_and_name_keeps_its_topic() {
        var sut = Sut();
        await sut.SyncAsync([_soportes.WithTerminal("term_a"), _otra.WithTerminal("term_b")]);

        await sut.SyncAsync([_soportes.WithTerminal("term_x"), _otra.WithTerminal("term_y")]);

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes", "create 101 w3 · Otra");
        _map.Links.Keys.Should().BeEquivalentTo("term_x", "term_y");
        _map.Links["term_x"].ThreadId.Should().Be(100);
    }

    [Fact]
    public async Task A_topic_saved_before_knowing_terminals_is_adopted_by_its_pane() {
        var sut = Sut();
        await sut.SyncAsync([_soportes]);

        await sut.SyncAsync([_soportes.WithTerminal("term_a")]);

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes");
        _map.Links.Should().ContainSingle().Which.Value.Should().Be(new SessionTopicLink("w3:pD", 100, "w3 · Soportes", SessionTopicState.Open, TerminalId: "term_a"));
    }

    [Fact]
    public async Task Returns_the_topic_of_each_live_session_including_those_deleted_by_hand() {
        var sut = Sut();
        await sut.SyncAsync([_soportes, _otra]);
        _gateway.Deleted.Add(100);

        var topics = await sut.SyncAsync([_soportes with { TabLabel = "Soportes 2" }, _otra]);

        topics.Select(t => (t.Session.Agent.PaneId, t.Topic.ThreadId, t.Topic.State)).Should().Equal(
            ("w3:pD", 100L, SessionTopicState.DeletedByUser),
            ("w3:pE", 101L, SessionTopicState.Open));
    }

    [Fact]
    public async Task A_topic_reserved_for_a_new_tab_becomes_its_topic_instead_of_a_new_one() {
        var sut = Sut();

        var reserved = await sut.ReserveForNewTabAsync("w3:pD", 45, "Mi tema");
        await sut.SyncAsync([_soportes.WithTerminal("term_a")]);

        reserved.Should().BeTrue();
        _gateway.Calls.Should().Equal("rename 45 w3 · Soportes");
        _map.Links.Should().ContainSingle().Which.Value.Should().Be(new SessionTopicLink("w3:pD", 45, "w3 · Soportes", SessionTopicState.Open, TerminalId: "term_a"));
    }

    [Fact]
    public async Task A_topic_that_already_has_a_session_is_not_reserved_again() {
        var sut = Sut();
        await sut.SyncAsync([_soportes]);

        var reserved = await sut.ReserveForNewTabAsync("w3:pZ", 100, "Otro");

        reserved.Should().BeFalse();
        _map.Links.Should().ContainSingle().Which.Key.Should().Be("w3:pD");
    }

    [Fact]
    public async Task A_released_reservation_leaves_the_topic_without_a_session_and_untouched() {
        var sut = Sut();
        await sut.ReserveForNewTabAsync("w3:pD", 45, "Mi tema");

        await sut.ReleaseReservationAsync(45);
        await MissingForAMinuteAsync(sut, _otra);

        _map.Links.Should().ContainSingle().Which.Key.Should().Be("w3:pE");
        _gateway.Calls.Should().Equal("create 100 w3 · Otra");
    }

    [Fact]
    public async Task A_tab_whose_topic_was_deleted_can_be_bound_to_a_topic_made_by_hand() {
        var sut = Sut();
        var session = _soportes.WithTerminal("term_a");
        await _map.SaveAsync("Telegram", _forumChatId, new SessionTopicLink("w3:pD", 100, "w3 · Soportes", SessionTopicState.Silenced, true, "term_a"));

        var bound = await sut.BindExistingAsync(session, 45, "Mi tema");
        await sut.SyncAsync([session]);

        bound.Should().BeTrue();
        _gateway.Calls.Should().Equal("rename 45 w3 · Soportes");
        _map.Links.Should().ContainSingle().Which.Value.Should().Be(new SessionTopicLink("w3:pD", 45, "w3 · Soportes", SessionTopicState.Open, TerminalId: "term_a"));
    }

    [Fact]
    public async Task A_tab_that_still_has_its_topic_is_not_moved_to_another() {
        var sut = Sut();
        await sut.SyncAsync([_soportes]);

        var bound = await sut.BindExistingAsync(_soportes, 45, "Mi tema");

        bound.Should().BeFalse();
        _map.Links["w3:pD"].ThreadId.Should().Be(100);
    }

    private HerdrTopicSynchronizer Sut() {
        var services = new ServiceCollection();
        services.AddSingleton<ISessionTopicMap>(_map);
        var scopes = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new HerdrTopicSynchronizer(scopes, [_gateway], new StaticOptions<TelegramForumOptions>(_options), _time, NullLogger<HerdrTopicSynchronizer>.Instance);
    }

    /// <summary>Dos ciclos sin la sesión, separados por un minuto: lo justo para que se cierre su tema.</summary>
    private async Task MissingForAMinuteAsync(HerdrTopicSynchronizer sut, params HerdrSession[] remaining) {
        await sut.SyncAsync(remaining);
        _time.Advance(TimeSpan.FromMinutes(1));
        await sut.SyncAsync(remaining);
    }

    private static HerdrSession Session(int number, string paneId, string workspaceId, string tabLabel) {
        var agent = new HerdrAgent(paneId, workspaceId, $"{workspaceId}:t{number}", "claude", "idle", "Claude Code", @"C:\src", false);
        return new HerdrSession(number, agent, tabLabel, Writable: true);
    }
}

internal static class HerdrSessionTestExtensions {
    public static HerdrSession WithTerminal(this HerdrSession session, string terminalId) {
        return session with { Agent = session.Agent with { TerminalId = terminalId } };
    }
}
