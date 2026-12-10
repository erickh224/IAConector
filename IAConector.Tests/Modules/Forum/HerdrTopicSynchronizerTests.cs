using FluentAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using Maxxa.Shared.Abstractions.Chat;
using Maxxa.Shared.Abstractions.Herdr;
using Maxxa.Shared.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace IAConector.Tests.Modules.Forum;

public class HerdrTopicSynchronizerTests {

    private const string ForumChatId = "-1009876543210";

    private readonly InMemorySessionTopicMap _map = new();
    private readonly FakeTopicGateway _gateway = new();
    private readonly TelegramForumOptions _options = new() { Mode = TelegramMode.Forum, ForumChatId = ForumChatId };

    private static readonly HerdrSession Soportes = Session(1, "w3:pD", "w3", "Soportes");
    private static readonly HerdrSession Otra = Session(2, "w3:pE", "w3", "Otra");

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
        await sut.SyncAsync([Soportes]);

        await sut.SyncAsync([Soportes with { WorkspaceLabel = "Generic" }]);

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes", "rename 100 Generic · Soportes");
        _map.Links.Should().ContainSingle().Which.Value.Should().Be(new SessionTopicLink("w3:pD", 100, "Generic · Soportes", SessionTopicState.Open));
    }

    [Fact]
    public async Task When_herdr_cannot_report_the_workspace_name_existing_topics_keep_their_name() {
        var sut = Sut();
        await sut.SyncAsync([Soportes with { WorkspaceLabel = "Generic" }]);

        await sut.SyncAsync([Soportes with { WorkspaceLabel = null }]);

        _gateway.Calls.Should().ContainSingle();
        _map.Links["w3:pD"].Name.Should().Be("Generic · Soportes");
    }

    [Fact]
    public async Task Workspace_without_a_name_in_herdr_falls_back_to_its_id() {
        await Sut().SyncAsync([Soportes with { WorkspaceLabel = "" }, Otra with { WorkspaceLabel = null }]);

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes", "create 101 w3 · Otra");
    }

    [Fact]
    public async Task Same_session_on_the_next_tick_does_nothing() {
        var sut = Sut();
        await sut.SyncAsync([Soportes]);

        await sut.SyncAsync([Session(2, "w3:pD", "w3", "Soportes")]);

        _gateway.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Renamed_tab_renames_the_topic() {
        var sut = Sut();
        await sut.SyncAsync([Soportes]);

        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes PG")]);

        _gateway.Calls.Last().Should().Be("rename 100 w3 · Soportes PG");
        _map.Links["w3:pD"].Name.Should().Be("w3 · Soportes PG");
    }

    [Fact]
    public async Task Closed_session_keeps_its_topic_open_for_one_missing_cycle_and_closes_it_on_the_second() {
        var sut = Sut();
        await sut.SyncAsync([Soportes, Otra]);

        await sut.SyncAsync([Otra]);
        _gateway.Calls.Should().NotContain("close 100");
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Open);

        await sut.SyncAsync([Otra]);
        _gateway.Calls.Should().Contain("close 100");
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Closed);
    }

    [Fact]
    public async Task Missing_cycles_must_be_consecutive() {
        var sut = Sut();
        await sut.SyncAsync([Soportes, Otra]);

        await sut.SyncAsync([Otra]);
        await sut.SyncAsync([Soportes, Otra]);
        await sut.SyncAsync([Otra]);

        _gateway.Calls.Should().NotContain(c => c.StartsWith("close"));
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Open);
    }

    [Fact]
    public async Task Empty_session_lists_never_count_as_a_missing_cycle() {
        var sut = Sut();
        await sut.SyncAsync([Soportes, Otra]);

        await sut.SyncAsync([]);
        await sut.SyncAsync([]);
        await sut.SyncAsync([Otra]);

        _gateway.Calls.Should().NotContain(c => c.StartsWith("close"));
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Open);
    }

    [Fact]
    public async Task Session_that_comes_back_reopens_the_same_topic() {
        var sut = Sut();
        await sut.SyncAsync([Soportes, Otra]);
        await sut.SyncAsync([Otra]);
        await sut.SyncAsync([Otra]);

        await sut.SyncAsync([Soportes, Otra]);

        _gateway.Calls.Last().Should().Be("reopen 100");
        _gateway.Calls.Count(c => c.StartsWith("create")).Should().Be(2);
        _map.Links["w3:pD"].Should().Be(new SessionTopicLink("w3:pD", 100, "w3 · Soportes", SessionTopicState.Open));
    }

    [Fact]
    public async Task Delete_policy_deletes_the_topic_and_a_returning_session_gets_a_new_one() {
        _options.ForumOnSessionClosed = ForumSessionClosedAction.Delete;
        var sut = Sut();
        await sut.SyncAsync([Soportes, Otra]);
        await sut.SyncAsync([Otra]);
        await sut.SyncAsync([Otra]);

        _gateway.Calls.Should().Contain("delete 100").And.NotContain(c => c.StartsWith("close"));
        _map.Links.Should().NotContainKey("w3:pD");

        await sut.SyncAsync([Soportes, Otra]);
        _gateway.Calls.Last().Should().Be("create 102 w3 · Soportes");
    }

    [Fact]
    public async Task Closed_topic_deleted_by_hand_is_replaced_when_the_session_comes_back() {
        var sut = Sut();
        await sut.SyncAsync([Soportes, Otra]);
        await sut.SyncAsync([Otra]);
        await sut.SyncAsync([Otra]);
        _gateway.Deleted.Add(100);

        await sut.SyncAsync([Soportes, Otra]);

        _gateway.Calls.Last().Should().Be("create 102 w3 · Soportes");
        _map.Links["w3:pD"].Should().Be(new SessionTopicLink("w3:pD", 102, "w3 · Soportes", SessionTopicState.Open));
    }

    [Fact]
    public async Task Topic_deleted_by_hand_is_not_recreated_by_the_cycle() {
        var sut = Sut();
        await sut.SyncAsync([Soportes]);
        _gateway.Deleted.Add(100);

        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes 2")]);
        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes 3")]);

        _gateway.Calls.Should().ContainSingle(c => c.StartsWith("create"));
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.DeletedByUser);
    }

    [Fact]
    public async Task Deleted_topic_is_recreated_once_with_new_activity_and_silenced_if_deleted_again() {
        var sut = Sut();
        await sut.SyncAsync([Soportes]);
        _gateway.Deleted.Add(100);

        var first = await sut.RecoverDeletedTopicAsync(Soportes);
        first.Should().Be(new ChatAddress(ForumChatId, 101));
        _map.Links["w3:pD"].Should().Be(new SessionTopicLink("w3:pD", 101, "w3 · Soportes", SessionTopicState.Open, RecreatedAfterDeletion: true));

        _gateway.Deleted.Add(101);
        var second = await sut.RecoverDeletedTopicAsync(Soportes);
        var third = await sut.RecoverDeletedTopicAsync(Soportes);

        second.Should().BeNull();
        third.Should().BeNull();
        _map.Links["w3:pD"].State.Should().Be(SessionTopicState.Silenced);
        _gateway.Calls.Count(c => c.StartsWith("create")).Should().Be(2);
    }

    [Fact]
    public async Task Closing_a_session_whose_topic_was_deleted_by_hand_just_forgets_it() {
        var sut = Sut();
        await sut.SyncAsync([Soportes, Otra]);
        _map.Links["w3:pD"] = _map.Links["w3:pD"] with { State = SessionTopicState.Silenced };

        await sut.SyncAsync([Otra]);
        await sut.SyncAsync([Otra]);

        _gateway.Calls.Should().NotContain(c => c.StartsWith("close"));
        _map.Links.Should().NotContainKey("w3:pD");
    }

    [Fact]
    public async Task A_failing_topic_does_not_stop_the_others() {
        _gateway.FailCreates = true;

        var act = () => Sut().SyncAsync([Soportes, Otra]);

        await act.Should().NotThrowAsync();
        _map.Links.Should().BeEmpty();
    }

    [Fact]
    public async Task Private_mode_touches_nothing() {
        _options.Mode = TelegramMode.Private;

        await Sut().SyncAsync([Soportes]);

        _gateway.Calls.Should().BeEmpty();
        _map.Links.Should().BeEmpty();
    }

    private HerdrTopicSynchronizer Sut() {
        var services = new ServiceCollection();
        services.AddSingleton<ISessionTopicMap>(_map);
        var scopes = services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
        return new HerdrTopicSynchronizer(scopes, [_gateway], new StaticOptions<TelegramForumOptions>(_options), NullLogger<HerdrTopicSynchronizer>.Instance);
    }

    private static HerdrSession Session(int number, string paneId, string workspaceId, string tabLabel) {
        var agent = new HerdrAgent(paneId, workspaceId, $"{workspaceId}:t{number}", "claude", "idle", "Claude Code", @"C:\src", false);
        return new HerdrSession(number, agent, tabLabel, Writable: true);
    }
}
