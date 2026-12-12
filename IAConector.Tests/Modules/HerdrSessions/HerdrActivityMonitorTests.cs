using AwesomeAssertions;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Tests.Modules.Forum;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

public partial class HerdrActivityMonitorTests {

    private const string _root = @"C:\Users\dev\source";
    private const string _owner = "1001";
    private const string _forumChatId = "-1009876543210";

    private readonly Mock<IHerdrClient> _herdrClientMock = new();
    private readonly Mock<IHerdrDelegationCoordinator> _delegationsMock = new();
    private readonly Mock<IChatButtonPrompt> _buttonsMock = new();
    private readonly HerdrSessionsOptions _options = new() { Enabled = true, AllowedRootPath = _root, WritableMode = HerdrWritableMode.All };
    private readonly TopicScreenSettings _screenSettings = new();
    private readonly ChatAccessOptions _accessOptions = new() {
        Owners = [new ChatAccessOwnerOptions { Channel = "Telegram", ExternalUserId = _owner }]
    };

    private readonly TelegramForumOptions _forum = new();
    private readonly InMemorySessionTopicMap _topicMap = new();
    private readonly FakeTopicGateway _gateway = new();
    private readonly ManualTimeProvider _time = new();
    private readonly List<(string ConversationId, string Text, IReadOnlyList<ChatButton> Buttons)> _sent = [];
    private HerdrAgent _agent = new("w1:p1", "w1", "w1:t1", "claude", "working", "Claude Code", _root, false, "", 5);

    public HerdrActivityMonitorTests() {
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_agent]);
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new HerdrTab("w1:t1", "w1", "Soportes")]);
        _delegationsMock.Setup(x => x.ListActive()).Returns([]);
        _buttonsMock.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _buttonsMock.Setup(x => x.SendWithButtonsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ChatButton>>(), It.IsAny<CancellationToken>()))
            .Returns<string, string, IReadOnlyList<ChatButton>, CancellationToken>((conversation, text, buttons, _) => {
                if(ChatAddress.Parse(conversation).ThreadId is { } thread && _gateway.Deleted.Contains(thread)) {
                    throw new ChatTopicNotFoundException("Bad Request: message thread not found");
                }

                _sent.Add((conversation, text, buttons));
                return Task.CompletedTask;
            });
    }

    private IHerdrActivityMonitor CreateSut(ILogger<HerdrActivityMonitor>? logger = null) {
        var services = new ServiceCollection();
        services.AddSingleton(_herdrClientMock.Object);
        services.AddSingleton(new HerdrCreatedSessionRegistry());
        services.AddSingleton(new HerdrControllerIdentity());
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(_options));
        services.AddScoped<IHerdrSessionManager, HerdrSessionManager>();
        services.AddSingleton<ISessionTopicMap>(_topicMap);
        services.AddSingleton<IHerdrTranscriptMarkStore>(_markStore);
        services.AddSingleton(_mediaSenderMock.Object);
        var provider = services.BuildServiceProvider();
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        var forum = new StaticOptionsMonitor<TelegramForumOptions>(_forum);
        var options = new StaticOptionsMonitor<HerdrSessionsOptions>(_options);
        var topics = new HerdrTopicSynchronizer(scopes, [_gateway], forum, _time, NullLogger<HerdrTopicSynchronizer>.Instance);
        var router = new HerdrNotificationRouter(scopes, topics, forum, new StaticOptionsMonitor<ChatAccessOptions>(_accessOptions), NullLogger<HerdrNotificationRouter>.Instance);
        var locator = new FixedTranscriptLocator(() => _transcriptFile);
        Marks = new HerdrTranscriptMarks(scopes, _time, NullLogger<HerdrTranscriptMarks>.Instance);
        ReplyFiles = new HerdrReplyFilesQueue(scopes, NullLogger<HerdrReplyFilesQueue>.Instance);
        var outbound = new[] { _outboundMock.Object };

        return new HerdrActivityMonitor(
            scopes,
            _herdrClientMock.Object,
            _delegationsMock.Object,
            outbound,
            [_buttonsMock.Object],
            topics,
            new HerdrTopicIcons([_gateway], scopes, forum, _time, NullLogger<HerdrTopicIcons>.Instance),
            router,
            new HerdrTurnMirror(locator, Marks, ReplyFiles, outbound, router, options, _time, NullLogger<HerdrTurnMirror>.Instance),
            new HerdrTurnProgress([_progressReporter], [_typingKeeper], locator, _screenSettings, options, _time, NullLogger<HerdrTurnProgress>.Instance),
            _screenSettings,
            options,
            _time,
            logger ?? NullLogger<HerdrActivityMonitor>.Instance);
    }

    /// <summary>Un ciclo del vigilante 10 s después del anterior: más de lo que done debe sostenerse para avisar que terminó.</summary>
    private Task TickAsync(IHerdrActivityMonitor sut) {
        _time.Advance(TimeSpan.FromSeconds(10));
        return sut.TickAsync();
    }

    /// <summary>El agente pasa a done y se lo ve así en dos ciclos: lo que pide el aviso de que terminó.</summary>
    private async Task FinishAsync(IHerdrActivityMonitor sut, long seq) {
        _agent = _agent with { Status = "done", StateSeq = seq };
        await TickAsync(sut);
        await TickAsync(sut);
    }

    [Fact]
    public async Task TickAsync_SessionFinishes_SendsItsLastReplyToTheOwnerWithAViewButton() {
        var sut = CreateSut();
        await TickAsync(sut);
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ReturnsAsync("❯ revisa el ticket\n● Read(ticket.md)\n● Listo: el ticket quedó en Diagnóstico.\n✻ Cooked for 4s");

        await FinishAsync(sut, 6);

        var sent = _sent.Should().ContainSingle().Subject;
        sent.ConversationId.Should().Be(_owner);
        sent.Text.Should().StartWith("✅ Soportes (#1) terminó").And.Contain("el ticket quedó en Diagnóstico");
        sent.Buttons.Should().ContainSingle().Which.CallbackData.Should().Be("ha:v:w1:p1");
    }

    [Fact]
    public async Task TickAsync_SessionAsksForPermission_SendsTheQuestionAndItsOptions() {
        var sut = CreateSut();
        await TickAsync(sut);
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Bash command\n  rm -rf bin\nDo you want to proceed?\n❯ 1. Yes\n  2. No");

        _agent = _agent with { Status = "blocked", StateSeq = 6 };
        await TickAsync(sut);

        var text = _sent.Should().ContainSingle().Subject.Text;
        text.Should().StartWith("⏸️ Soportes (#1) espera tu respuesta").And.Contain("Do you want to proceed?").And.Contain("1. Yes").And.Contain("2. No");
    }

    private void UseForum() {
        _forum.Mode = TelegramMode.Forum;
        _forum.ForumChatId = _forumChatId;
    }

    private string TopicOf(string key) {
        return $"{_forumChatId}:{_topicMap.Links[key].ThreadId}";
    }

    [Fact]
    public async Task TickAsync_SessionWithTopicAsksForPermission_ShowsTheDialogWithButtonsInItsTopic() {
        UseForum();
        var sut = CreateSut();
        await TickAsync(sut);

        _agent = _agent with { Status = "blocked", StateSeq = 6 };
        await TickAsync(sut);

        _delegationsMock.Verify(x => x.PresentBlockedAsync(It.Is<HerdrSession>(s => s.Agent.PaneId == "w1:p1"), ChatChannel.Telegram, TopicOf("w1:p1"), It.IsAny<CancellationToken>()), Times.Once);
        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task TickAsync_PermissionPendingBeforeARestart_IsShownOnTheFirstTick() {
        UseForum();
        _agent = _agent with { Status = "blocked", StateSeq = 6 };

        await TickAsync(CreateSut());

        _delegationsMock.Verify(x => x.PresentBlockedAsync(It.IsAny<HerdrSession>(), ChatChannel.Telegram, TopicOf("w1:p1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TickAsync_BlockedSessionAlreadyFollowedByADelegation_LetsTheCoordinatorDecideWhatTheTopicGets() {
        UseForum();
        _agent = _agent with { Status = "blocked", StateSeq = 6, TerminalId = "term_1" };
        _delegationsMock.Setup(x => x.ListActive()).Returns([new HerdrDelegationSnapshot("d1", 1, "Soportes", "w1:p1", "esperando tu permiso", "borra", TimeSpan.Zero, "term_1")]);

        await TickAsync(CreateSut());

        _delegationsMock.Verify(x => x.PresentBlockedAsync(It.Is<HerdrSession>(s => s.Key == "term_1"), ChatChannel.Telegram, TopicOf("term_1"), It.IsAny<CancellationToken>()), Times.Once);
        _sent.Should().BeEmpty();
    }

    [Theory]
    [InlineData("en cola")]
    [InlineData("entregando el aviso final")]
    public async Task TickAsync_BlockedSessionWhoseOnlyDelegationIsNotSentYetOrAlreadyDone_StillGetsItsDialog(string state) {
        UseForum();
        _agent = _agent with { Status = "blocked", StateSeq = 6, TerminalId = "term_1" };
        _delegationsMock.Setup(x => x.ListActive()).Returns([new HerdrDelegationSnapshot("d1", 1, "Soportes", "w1:p1", state, "corre los tests", TimeSpan.Zero, "term_1", Following: false)]);

        await TickAsync(CreateSut());

        _delegationsMock.Verify(x => x.PresentBlockedAsync(It.Is<HerdrSession>(s => s.Key == "term_1"), ChatChannel.Telegram, TopicOf("term_1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TickAsync_TerminalTurnThatWentThroughAPermissionButton_StillAnnouncesItsEndFromTheScreen() {
        UseForum();
        _options.MirrorTerminalTurns = false;
        _agent = _agent with { Status = "idle", StateSeq = 5, TerminalId = "term_1" };
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>())).ReturnsAsync("● Listo: corrí los tests.");
        var watch = new HerdrDelegationSnapshot("w1", 1, "Soportes", "w1:p1", "esperando tu permiso", "(permiso pedido en la terminal)", TimeSpan.Zero, "term_1", IsWatch: true);
        var sut = CreateSut();
        await TickAsync(sut);

        _agent = _agent with { Status = "blocked", StateSeq = 6 };
        _delegationsMock.Setup(x => x.ListActive()).Returns([watch]);
        await TickAsync(sut);
        _agent = _agent with { Status = "working", StateSeq = 7 };
        await TickAsync(sut);
        _agent = _agent with { Status = "idle", StateSeq = 8 };
        await TickAsync(sut);
        _delegationsMock.Setup(x => x.ListActive()).Returns([]);
        await TickAsync(sut);
        await TickAsync(sut);

        _sent.Should().ContainSingle().Which.Text.Should().StartWith("✅ Soportes (#1) terminó").And.Contain("corrí los tests");
    }

    [Fact]
    public async Task TickAsync_ReadOnlySessionWithTopic_KeepsTheTextNotice() {
        UseForum();
        _options.WritableMode = HerdrWritableMode.Names;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Do you want to proceed?\n❯ 1. Yes\n  2. No");
        var sut = CreateSut();
        await TickAsync(sut);

        _agent = _agent with { Status = "blocked", StateSeq = 6 };
        await TickAsync(sut);

        _delegationsMock.Verify(x => x.PresentBlockedAsync(It.IsAny<HerdrSession>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _sent.Should().ContainSingle().Which.Text.Should().StartWith("⏸️ Soportes (#1) espera tu respuesta");
    }

    [Fact]
    public async Task TickAsync_WithoutOwners_SendsNothing() {
        _accessOptions.Owners = [];
        var sut = CreateSut();
        await TickAsync(sut);

        await FinishAsync(sut, 6);

        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task HandleButtonAsync_ViewFromTheOwner_ReturnsTheScreen() {
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("● Listo: el ticket quedó en Diagnóstico.");

        var outcome = await CreateSut().HandleButtonAsync("ha:v:w1:p1", ChatChannel.Telegram, _owner);

        outcome.Reply.Should().StartWith("👀 Soportes (#1)").And.Contain("el ticket quedó en Diagnóstico");
    }

    [Fact]
    public async Task The_screen_notices_of_a_topic_follow_the_lines_set_with_monitor_there() {
        UseForum();
        _options.MirrorTerminalTurns = false;
        _agent = _agent with { Status = "idle", StateSeq = 5, TerminalId = "term_1" };
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>())).ReturnsAsync("● Listo.");
        var sut = CreateSut();
        await TickAsync(sut);
        _screenSettings.Set(TopicOf("term_1"), 150);

        _agent = _agent with { Status = "working", StateSeq = 6 };
        await TickAsync(sut);
        _agent = _agent with { Status = "idle", StateSeq = 7 };
        await TickAsync(sut);
        await TickAsync(sut);
        await sut.HandleButtonAsync("ha:v:w1:p1", ChatChannel.Telegram, _owner, TopicOf("term_1"));

        _sent.Should().ContainSingle().Which.Text.Should().StartWith("✅ Soportes (#1) terminó");
        _herdrClientMock.Verify(x => x.ReadAsync("w1:p1", 150, It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        _herdrClientMock.Verify(x => x.ReadAsync("w1:p1", It.Is<int>(n => n != 150), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleButtonAsync_FromSomeoneElse_DoesNotReadTheSession() {
        var outcome = await CreateSut().HandleButtonAsync("ha:v:w1:p1", ChatChannel.Telegram, "999");

        outcome.Reply.Should().BeNull();
        _herdrClientMock.Verify(x => x.ReadAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleButtonAsync_SessionAlreadyClosed_SaysSo() {
        var outcome = await CreateSut().HandleButtonAsync("ha:v:w9:p9", ChatChannel.Telegram, _owner);

        outcome.Reply.Should().Contain("ya no está abierta");
    }

    [Fact]
    public async Task TickAsync_InForumMode_SendsTheNoticeToTheSessionTopicOnly() {
        _forum.Mode = TelegramMode.Forum;
        _forum.ForumChatId = _forumChatId;
        _forum.WorkspaceNames["w1"] = "Soportes WS";
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>())).ReturnsAsync("● Listo.");
        var sut = CreateSut();
        await TickAsync(sut);

        await FinishAsync(sut, 6);

        var topic = _topicMap.Links["w1:p1"];
        topic.Name.Should().Be("Soportes WS · Soportes");
        _sent.Should().ContainSingle().Which.ConversationId.Should().Be($"{_forumChatId}:{topic.ThreadId}");
    }

    [Fact]
    public async Task TickAsync_InForumModeWithoutTopic_FallsBackToTheOwnerPrivateChat() {
        _forum.Mode = TelegramMode.Forum;
        _forum.ForumChatId = _forumChatId;
        _gateway.FailCreates = true;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>())).ReturnsAsync("● Listo.");
        var sut = CreateSut();
        await TickAsync(sut);

        await FinishAsync(sut, 6);

        _sent.Should().ContainSingle().Which.ConversationId.Should().Be(_owner);
    }

    [Fact]
    public async Task TickAsync_TopicDeletedByHand_RecreatesItOnceAndNeverFallsBackToPrivate() {
        _forum.Mode = TelegramMode.Forum;
        _forum.ForumChatId = _forumChatId;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>())).ReturnsAsync("● Listo.");
        var sut = CreateSut();
        await TickAsync(sut);
        var original = _topicMap.Links["w1:p1"].ThreadId;
        _gateway.Deleted.Add(original);

        await FinishAsync(sut, 6);

        var recreated = _topicMap.Links["w1:p1"];
        recreated.ThreadId.Should().NotBe(original);
        recreated.RecreatedAfterDeletion.Should().BeTrue();
        _sent.Should().ContainSingle().Which.ConversationId.Should().Be($"{_forumChatId}:{recreated.ThreadId}");
    }

    [Fact]
    public async Task TickAsync_TopicDeletedAgainAfterRecreation_SilencesTheSession() {
        _forum.Mode = TelegramMode.Forum;
        _forum.ForumChatId = _forumChatId;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>())).ReturnsAsync("● Listo.");
        var sut = CreateSut();
        await TickAsync(sut);
        _gateway.Deleted.Add(_topicMap.Links["w1:p1"].ThreadId);
        await FinishAsync(sut, 6);
        _gateway.Deleted.Add(_topicMap.Links["w1:p1"].ThreadId);
        _sent.Clear();

        _agent = _agent with { Status = "working", StateSeq = 7 };
        await TickAsync(sut);
        await FinishAsync(sut, 8);
        _agent = _agent with { Status = "working", StateSeq = 9 };
        await TickAsync(sut);
        await FinishAsync(sut, 10);

        _sent.Should().BeEmpty();
        _topicMap.Links["w1:p1"].State.Should().Be(SessionTopicState.Silenced);
        _gateway.Calls.Count(c => c.StartsWith("create")).Should().Be(2);
    }

    [Fact]
    public async Task TickAsync_InForumMode_ShowsTheSessionStatusAsItsTopicIcon() {
        _forum.Mode = TelegramMode.Forum;
        _forum.ForumChatId = _forumChatId;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>())).ReturnsAsync("● Listo.");
        var sut = CreateSut();
        await TickAsync(sut);
        var thread = _topicMap.Links["w1:p1"].ThreadId;

        await FinishAsync(sut, 6);

        _gateway.Calls.Where(c => c.StartsWith("icon")).Should().Equal(
            $"icon {thread} {FakeTopicGateway.WorkingIconId}",
            $"icon {thread} {FakeTopicGateway.DoneIconId}");
        _sent.Should().ContainSingle().Which.Text.Should().StartWith("✅ Soportes (#1) terminó");
    }

    [Fact]
    public async Task TickAsync_IdleForAnInstantOnFiveSecondTicks_DoesNotSayTheSessionFinished() {
        var sut = CreateSut();
        await sut.TickAsync();

        _time.Advance(TimeSpan.FromSeconds(5));
        _agent = _agent with { Status = "idle", StateSeq = 6 };
        await sut.TickAsync();
        _time.Advance(TimeSpan.FromSeconds(5));
        _agent = _agent with { Status = "working", StateSeq = 7 };
        await sut.TickAsync();

        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task HandleButtonAsync_InTheForumGroup_ChecksWhoPressedNotWhere() {
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("● Listo.");

        var fromOwner = await CreateSut().HandleButtonAsync("ha:v:w1:p1", ChatChannel.Telegram, _owner);
        var fromOtherChannel = await CreateSut().HandleButtonAsync("ha:v:w1:p1", ChatChannel.WhatsApp, _owner);

        fromOwner.Reply.Should().NotBeNull();
        fromOtherChannel.Reply.Should().BeNull();
    }

    [Fact]
    public async Task TickAsync_WhenHerdrIsDown_WarnsOnceAndSaysWhenItIsBack() {
        var logger = new RecordingLogger<HerdrActivityMonitor>();
        var sut = CreateSut(logger);
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("herdr terminó con código 1: server not running"));

        await TickAsync(sut);
        await TickAsync(sut);
        await TickAsync(sut);
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_agent]);
        await TickAsync(sut);
        await TickAsync(sut);

        logger.Entries.Where(e => e.Level >= LogLevel.Information).Select(e => e.Level).Should().Equal(LogLevel.Warning, LogLevel.Information);
        logger.Entries.Should().OnlyContain(e => e.Exception == null);
    }

    [Fact]
    public async Task TickAsync_WhenHerdrGoesDown_StopsTypingInTheTopic() {
        UseForum();
        var sut = CreateSut();
        await TickAsync(sut);
        _typingKeeper.Active.Should().ContainSingle();

        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("herdr terminó con código 1: server not running"));
        await TickAsync(sut);

        _typingKeeper.Active.Should().BeEmpty();
    }

    [Fact]
    public async Task TickAsync_WhenAPendingPermissionKeepsFailingToShow_WarnsOnceUntilItWorks() {
        UseForum();
        _agent = _agent with { Status = "blocked" };
        var logger = new RecordingLogger<HerdrActivityMonitor>();
        var sut = CreateSut(logger);
        var fail = true;
        _delegationsMock.Setup(x => x.PresentBlockedAsync(It.IsAny<HerdrSession>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => fail ? throw new InvalidOperationException("pane not found") : true);

        await TickAsync(sut);
        await TickAsync(sut);
        await TickAsync(sut);
        fail = false;
        await TickAsync(sut);
        fail = true;
        await TickAsync(sut);

        logger.Entries.Where(e => e.Level >= LogLevel.Warning).Should().HaveCount(2).And.OnlyContain(e => e.Exception == null);
    }

    private sealed class RecordingLogger<T> : ILogger<T> {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
            lock(Entries) {
                Entries.Add((logLevel, formatter(state, exception), exception));
            }
        }
    }

    private sealed class StaticOptionsMonitor<T>(T value) : IOptionsMonitor<T> {
        public T CurrentValue => value;

        public T Get(string? name) => value;

        public IDisposable? OnChange(Action<T, string?> listener) => null;
    }
}
