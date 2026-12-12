using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Modules.Workspaces;
using IAConector.Application.Options;
using IAConector.Domain.Services.Security;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.ChatCommands;

public class AgentSessionCreationTests : IDisposable {

    private const string _forumChatId = "-1009876543210";
    private const string _pane = "w2:p9";
    private const string _dialogOnNo = "Do you trust the files in this folder?\n\n   1. Yes, I trust this folder\n ❯ 2. No, exit";
    private const string _dialogOnYes = "Do you trust the files in this folder?\n\n ❯ 1. Yes, I trust this folder\n   2. No, exit";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"iac-nuevo-{Guid.NewGuid():N}");
    private readonly Mock<IHerdrClient> _herdr = new();
    private readonly Mock<IHerdrSessionManager> _sessions = new();
    private readonly Mock<IHerdrTopicSynchronizer> _topics = new();
    private readonly Mock<IWorkspaceCatalogManager> _workspaces = new();
    private readonly Mock<ICurrentChatUser> _user = new();
    private readonly HerdrCreatedSessionRegistry _created = new();
    private readonly HerdrSessionsOptions _options;
    private readonly List<string> _screens = [];
    private readonly List<string> _keys = [];
    private int _screenIndex;
    private TaskCompletionSource _agentReady = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public AgentSessionCreationTests() {
        Directory.CreateDirectory(Path.Combine(_root, "repo"));
        _options = new HerdrSessionsOptions { Enabled = true, AllowCreateSessions = true, AllowedRootPath = _root };
        _user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns(true);
        _herdr.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new HerdrAgent("w1:p1", "w1", "w1:t1", "claude", "idle", "", _root, false, StateSeq: 90),
            new HerdrAgent("w2:p1", "w2", "w2:t1", "claude", "idle", "", _root, true, StateSeq: 10)
        ]);
        _herdr.Setup(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(_pane);
        _herdr.Setup(x => x.StartAgentAsync(_pane, It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(() => _agentReady.Task);
        _herdr.Setup(x => x.ReadAsync(_pane, It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _screens.Count == 0 ? string.Empty : _screens[Math.Min(_screenIndex++, _screens.Count - 1)]);
        _herdr.Setup(x => x.SendKeysAsync(_pane, It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, IReadOnlyList<string>, CancellationToken>((_, keys, _) => {
                _keys.AddRange(keys);
                if(keys.Contains("enter")) {
                    _agentReady.TrySetResult();
                }
            })
            .Returns(Task.CompletedTask);
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([NewSession()]);
        _topics.Setup(x => x.SyncAsync(It.IsAny<IReadOnlyList<HerdrSession>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<HerdrSession> sessions, CancellationToken _) => [new HerdrSessionTopic(sessions[0], new SessionTopicLink(_pane, 77, "repo", SessionTopicState.Open))]);
    }

    [Fact]
    public async Task Opens_claude_in_the_folder_accepts_the_trust_prompt_and_links_the_topic() {
        _screens.AddRange(["arrancando…", _dialogOnNo, _dialogOnYes]);

        var result = await CreateSut().CreateAsync("repo Mi repo", Message());

        _herdr.Verify(x => x.CreateTabAsync("w2", Path.Combine(_root, "repo"), "Mi repo", It.IsAny<CancellationToken>()), Times.Once);
        _keys.Should().Equal("up", "enter");
        _created.Contains(_pane).Should().BeTrue();
        result.Reply.Should().Contain("Abrí «Mi repo» (#5)").And.Contain("https://t.me/c/9876543210/77");
        result.Keyboard!.Single().Single().Url.Should().Be("https://t.me/c/9876543210/77");
    }

    [Fact]
    public async Task The_trust_prompt_is_not_answered_when_the_cursor_cannot_be_put_on_yes() {
        _screens.AddRange([_dialogOnNo]);
        _herdr.Setup(x => x.StartAgentAsync(_pane, It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("no quedó listo"));

        var result = await CreateSut().CreateAsync("repo", Message());

        _keys.Should().NotContain("enter");
        result.Reply.Should().Contain("Claude Code no arrancó").And.Contain("no quedó listo");
    }

    [Fact]
    public async Task Without_a_trust_prompt_it_just_waits_for_claude() {
        _agentReady.SetResult();

        var result = await CreateSut().CreateAsync("repo", Message());

        _keys.Should().BeEmpty();
        result.Reply.Should().StartWith("✅ Abrí «repo»");
    }

    [Theory]
    [InlineData("..")]
    [InlineData("repo/../..")]
    [InlineData(@"C:\Windows")]
    public async Task A_folder_outside_the_allowed_root_is_refused(string folder) {
        var result = await CreateSut().CreateAsync(folder, Message());

        result.Reply.Should().Contain("fuera de la permitida");
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_link_inside_the_root_that_points_outside_is_refused() {
        var outside = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"iac-fuera-{Guid.NewGuid():N}"));
        try {
            try {
                Directory.CreateSymbolicLink(Path.Combine(_root, "atajo"), outside.FullName);
            } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
                return;
            }

            var result = await CreateSut().CreateAsync("atajo", Message());

            result.Reply.Should().Contain("fuera de la permitida");
            _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        } finally {
            outside.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task A_catalog_repo_outside_the_root_is_refused_too() {
        _workspaces.Setup(x => x.ResolvePath("sistema")).Returns(@"C:\Windows");

        var result = await CreateSut().CreateAsync("sistema", Message());

        result.Reply.Should().Contain("fuera de la permitida");
    }

    [Fact]
    public async Task A_catalog_repo_inside_the_root_is_found_by_name() {
        _workspaces.Setup(x => x.ResolvePath("cartera")).Returns(Path.Combine(_root, "repo"));
        _agentReady.SetResult();

        await CreateSut().CreateAsync("cartera", Message());

        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), Path.Combine(_root, "repo"), "cartera", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_missing_folder_is_refused() {
        var result = await CreateSut().CreateAsync("no-existe", Message());

        result.Reply.Should().Contain("no existe");
    }

    [Fact]
    public async Task The_configured_workspace_wins_and_without_sessions_herdr_picks_one() {
        _agentReady.SetResult();
        _options.CreateSessionsWorkspaceId = "w7";
        await CreateSut().CreateAsync("repo", Message());

        _options.CreateSessionsWorkspaceId = string.Empty;
        _herdr.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([]);
        await CreateSut().CreateAsync("repo", Message());

        _herdr.Verify(x => x.CreateTabAsync("w7", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        _herdr.Verify(x => x.CreateTabAsync("", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task When_creating_is_off_it_explains_how_to_turn_it_on() {
        _options.AllowCreateSessions = false;

        var result = await CreateSut().CreateAsync("repo", Message());

        result.Reply.Should().Contain("AllowCreateSessions");
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Only_the_owner_opens_sessions() {
        _user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns(false);

        var result = await CreateSut().CreateAsync("repo", Message());

        result.Reply.Should().Contain("Solo el owner");
    }

    [Theory]
    [InlineData(_dialogOnYes, true, 0)]
    [InlineData(_dialogOnNo, false, 1)]
    [InlineData("Do you want to proceed?\n❯ 1. Yes\n  2. No", null, 0)]
    [InlineData(" ❯ 1. Yes, I trust this folder\n   2. No, exit", null, 0)]
    public void The_trust_dialog_is_recognized_only_with_its_question(string screen, bool? onYes, int moves) {
        var dialog = TrustDialog.Read(screen);

        (dialog?.OnYes).Should().Be(onYes);
        (dialog?.Keys.Count ?? 0).Should().Be(moves);
    }

    [Fact]
    public async Task Opening_in_a_topic_reserves_it_before_claude_starts_and_names_the_tab_after_the_topic() {
        _agentReady.SetResult();
        var order = new List<string>();
        _topics.Setup(x => x.ReserveForNewTabAsync(_pane, 45, "Mi tema", It.IsAny<CancellationToken>())).Callback(() => order.Add("reserve")).ReturnsAsync(true);
        _herdr.Setup(x => x.StartAgentAsync(_pane, It.IsAny<string>(), It.IsAny<CancellationToken>())).Callback(() => order.Add("start")).Returns(Task.CompletedTask);
        _topics.Setup(x => x.SyncAsync(It.IsAny<IReadOnlyList<HerdrSession>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<HerdrSession> sessions, CancellationToken _) => [new HerdrSessionTopic(sessions[0], new SessionTopicLink(_pane, 45, "w2 · Mi tema", SessionTopicState.Open))]);

        var result = await CreateSut().CreateInTopicAsync("repo", new ForumTopicTarget(45, "Mi tema"));

        order.Should().Equal("reserve", "start");
        _herdr.Verify(x => x.CreateTabAsync("w2", Path.Combine(_root, "repo"), "Mi tema", It.IsAny<CancellationToken>()), Times.Once);
        result.Reply.Should().Contain("Este tema ya es el de esa sesión");
        result.Keyboard.Should().BeNull();
    }

    [Fact]
    public async Task Opening_in_a_topic_without_a_known_name_uses_the_folder_name() {
        _agentReady.SetResult();
        _topics.Setup(x => x.ReserveForNewTabAsync(_pane, 45, "repo", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        await CreateSut().CreateInTopicAsync("repo", new ForumTopicTarget(45, null));

        _herdr.Verify(x => x.CreateTabAsync("w2", Path.Combine(_root, "repo"), "repo", It.IsAny<CancellationToken>()), Times.Once);
        _topics.Verify(x => x.ReserveForNewTabAsync(_pane, 45, "repo", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task When_claude_does_not_start_the_topic_is_given_back() {
        _herdr.Setup(x => x.StartAgentAsync(_pane, It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("no quedó listo"));
        _topics.Setup(x => x.ReserveForNewTabAsync(_pane, 45, "Mi tema", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await CreateSut().CreateInTopicAsync("repo", new ForumTopicTarget(45, "Mi tema"));

        result.Reply.Should().Contain("Claude Code no arrancó");
        _topics.Verify(x => x.ReleaseReservationAsync(45, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Opening_in_a_topic_follows_the_same_rules_as_nuevo() {
        _options.AllowCreateSessions = false;

        var result = await CreateSut().CreateInTopicAsync("repo", new ForumTopicTarget(45, "Mi tema"));

        result.Reply.Should().Contain("\"AllowCreateSessions\": true");
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _topics.Verify(x => x.ReserveForNewTabAsync(It.IsAny<string>(), It.IsAny<long>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    public void Dispose() {
        if(Directory.Exists(_root)) {
            Directory.Delete(_root, recursive: true);
        }
    }

    private AgentSessionCreationManager CreateSut() {
        var forum = new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };
        return new AgentSessionCreationManager(
            _herdr.Object,
            new ClaudeSessionLauncher(_herdr.Object, TimeProvider.System, NullLogger<ClaudeSessionLauncher>.Instance) { PollInterval = TimeSpan.FromMilliseconds(5) },
            _sessions.Object,
            _created,
            _topics.Object,
            _workspaces.Object,
            new StaticOptions<HerdrSessionsOptions>(_options),
            new StaticOptions<TelegramForumOptions>(forum),
            _user.Object,
            TimeProvider.System,
            NullLogger<AgentSessionCreationManager>.Instance) { SessionWaitInterval = TimeSpan.Zero };
    }

    private HerdrSession NewSession() {
        return new HerdrSession(5, new HerdrAgent(_pane, "w2", "w2:t9", "claude", "idle", "Claude Code", Path.Combine(_root, "repo"), false, TerminalId: "term_n"), "Mi repo", true);
    }

    private static InboundChatMessage Message() {
        return new InboundChatMessage {
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = _forumChatId,
            Sender = new ChatUser { Id = "1001" },
            Text = "/nuevo"
        };
    }
}
