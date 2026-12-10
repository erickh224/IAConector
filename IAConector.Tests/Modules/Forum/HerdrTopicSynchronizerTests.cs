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

    [Fact]
    public async Task New_session_gets_a_topic_named_by_workspace_and_tab_without_its_number() {
        _options.WorkspaceNames["w3"] = "w3";

        await Sut().SyncAsync([Session(7, "w3:pD", "w3", "Soportes")]);

        _gateway.Calls.Should().Equal("create 100 w3 · Soportes");
        _map.Links["w3:pD"].Should().Be(new SessionTopicLink("w3:pD", 100, "w3 · Soportes", true));
    }

    [Fact]
    public async Task Workspace_alias_is_used_when_configured() {
        _options.WorkspaceNames["w2"] = "Garantías";

        await Sut().SyncAsync([Session(1, "w2:p1", "w2", "Fianzas")]);

        _map.Links["w2:p1"].Name.Should().Be("Garantías · Fianzas");
    }

    [Fact]
    public async Task Same_session_on_the_next_tick_does_nothing() {
        var sut = Sut();
        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes")]);

        await sut.SyncAsync([Session(2, "w3:pD", "w3", "Soportes")]);

        _gateway.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Renamed_tab_renames_the_topic() {
        var sut = Sut();
        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes")]);

        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes PG")]);

        _gateway.Calls.Last().Should().Be("rename 100 w3 · Soportes PG");
        _map.Links["w3:pD"].Name.Should().Be("w3 · Soportes PG");
    }

    [Fact]
    public async Task Closed_session_closes_its_topic_and_reopens_it_when_the_pane_comes_back() {
        var sut = Sut();
        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes"), Session(2, "w3:pE", "w3", "Otra")]);

        await sut.SyncAsync([Session(1, "w3:pE", "w3", "Otra")]);
        _gateway.Calls.Should().Contain("close 100");
        _map.Links["w3:pD"].IsOpen.Should().BeFalse();

        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes"), Session(2, "w3:pE", "w3", "Otra")]);
        _gateway.Calls.Last().Should().Be("reopen 100");
        _map.Links["w3:pD"].IsOpen.Should().BeTrue();
    }

    [Fact]
    public async Task Empty_session_list_never_closes_topics_in_bulk() {
        var sut = Sut();
        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes")]);

        await sut.SyncAsync([]);

        _gateway.Calls.Should().NotContain(c => c.StartsWith("close"));
        _map.Links["w3:pD"].IsOpen.Should().BeTrue();
    }

    [Fact]
    public async Task Topics_stay_open_when_closing_is_disabled() {
        _options.CloseTopicsOfClosedSessions = false;
        var sut = Sut();
        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes"), Session(2, "w3:pE", "w3", "Otra")]);

        await sut.SyncAsync([Session(1, "w3:pE", "w3", "Otra")]);

        _gateway.Calls.Should().NotContain(c => c.StartsWith("close"));
    }

    [Fact]
    public async Task Topic_deleted_by_hand_is_created_again() {
        var sut = Sut();
        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes")]);
        _gateway.Deleted.Add(100);

        await sut.SyncAsync([Session(1, "w3:pD", "w3", "Soportes 2")]);

        _gateway.Calls.Last().Should().Be("create 101 w3 · Soportes 2");
        _map.Links["w3:pD"].ThreadId.Should().Be(101);
    }

    [Fact]
    public async Task A_failing_topic_does_not_stop_the_others() {
        _gateway.FailCreates = true;

        var act = () => Sut().SyncAsync([Session(1, "w3:pD", "w3", "Soportes"), Session(2, "w3:pE", "w3", "Otra")]);

        await act.Should().NotThrowAsync();
        _map.Links.Should().BeEmpty();
    }

    [Fact]
    public async Task Private_mode_touches_nothing() {
        _options.Mode = TelegramMode.Private;

        await Sut().SyncAsync([Session(1, "w3:pD", "w3", "Soportes")]);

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
