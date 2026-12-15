using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrControllerKeeperTests : IDisposable {

    private const string _pane = "w2:p7";
    private const string _trustOnYes = "Do you trust the files in this folder?\n\n ❯ 1. Yes, I trust this folder\n   2. No, exit";

    private static readonly TimeSpan _interval = TimeSpan.FromSeconds(60);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"iac-controlador-{Guid.NewGuid():N}");
    private readonly Mock<IHerdrClient> _herdr = new();
    private readonly Mock<IHerdrSessionManager> _sessions = new();
    private readonly Mock<IHerdrTopicSynchronizer> _topics = new();
    private readonly HerdrControllerIdentity _identity = new();
    private readonly RecordingLogger<HerdrControllerKeeper> _logger = new();
    private readonly HerdrSessionsOptions _options;
    private readonly List<HerdrAgent> _agents = [];
    private readonly List<HerdrTab> _tabs = [];
    private readonly List<HerdrPane> _panes = [];
    private readonly List<IChatBotProfile> _botProfiles = [];
    private readonly List<string> _keys = [];
    private string _screen = _trustOnYes;
    private TaskCompletionSource _agentReady = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public HerdrControllerKeeperTests() {
        Directory.CreateDirectory(Path.Combine(_root, "control"));
        _options = new HerdrSessionsOptions {
            Enabled = true,
            AllowedRootPath = _root,
            WritableMode = HerdrWritableMode.Names,
            Controller = new HerdrControllerOptions { Enabled = true, Folder = "control", CheckIntervalSeconds = 60 }
        };
        _herdr.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _agents.ToList());
        _herdr.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _tabs.ToList());
        _herdr.Setup(x => x.ListPanesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _panes.ToList());
        _herdr.Setup(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, string, CancellationToken>((workspace, cwd, label, _) => {
                _tabs.Add(new HerdrTab("w2:t7", workspace, label));
                _panes.Add(new HerdrPane(_pane, "w2:t7", workspace, "", cwd));
            })
            .ReturnsAsync(_pane);
        _herdr.Setup(x => x.StartAgentAsync(_pane, It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(() => _agentReady.Task);
        _herdr.Setup(x => x.ReadAsync(_pane, It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(() => _screen);
        _herdr.Setup(x => x.SendKeysAsync(_pane, It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, IReadOnlyList<string>, CancellationToken>((_, keys, _) => {
                _keys.AddRange(keys);
                if(keys.Contains("enter")) {
                    _agentReady.TrySetResult();
                }
            })
            .Returns(Task.CompletedTask);
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [new HerdrSession(3, new HerdrAgent(_pane, "w2", "w2:t7", "claude", "idle", "", Path.Combine(_root, "control"), false, "controlador", TerminalId: "term_ctl"), "controlador", true)]);
        _topics.Setup(x => x.SyncAsync(It.IsAny<IReadOnlyList<HerdrSession>>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    [Fact]
    public async Task When_missing_twice_it_opens_the_controller_in_its_folder_accepts_the_trust_prompt_and_syncs_its_topic() {
        var sut = CreateSut();

        await sut.CheckAsync();
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        var delay = await sut.CheckAsync();

        _herdr.Verify(x => x.CreateTabAsync("", Path.Combine(_root, "control"), "controlador", It.IsAny<CancellationToken>()), Times.Once);
        _herdr.Verify(x => x.StartAgentAsync(_pane, "controlador", It.IsAny<CancellationToken>()), Times.Once);
        _keys.Should().Equal("enter");
        _identity.TerminalId.Should().Be("term_ctl");
        _topics.Verify(x => x.SyncAsync(It.Is<IReadOnlyList<HerdrSession>>(s => s.Single().Agent.PaneId == _pane), It.IsAny<CancellationToken>()), Times.Once);
        delay.Should().Be(_interval);
    }

    [Fact]
    public async Task The_configured_workspace_is_used() {
        _options.Controller.WorkspaceId = "w9";
        var sut = CreateSut();

        await sut.CheckAsync();
        await sut.CheckAsync();

        _herdr.Verify(x => x.CreateTabAsync("w9", It.IsAny<string>(), "controlador", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_present_controller_is_left_alone_and_remembered_by_its_terminal() {
        _tabs.Add(new HerdrTab("w1:t1", "w1", " Controlador "));
        _agents.Add(new HerdrAgent("w1:p1", "w1", "w1:t1", "claude", "idle", "", _root, false, TerminalId: "term_viejo"));
        var sut = CreateSut();

        for(var i = 0; i < 4; i++) {
            await sut.CheckAsync();
        }

        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _identity.TerminalId.Should().Be("term_viejo");
    }

    [Fact]
    public async Task A_renamed_tab_still_counts_as_the_controller_by_its_terminal() {
        var sut = CreateSut();
        await sut.CheckAsync();
        await sut.CheckAsync();
        _tabs.Clear();
        _tabs.Add(new HerdrTab("w2:t7", "w2", "otro nombre"));
        _agents.Add(new HerdrAgent(_pane, "w2", "w2:t7", "claude", "idle", "", _root, false, "otro", TerminalId: "term_ctl"));

        for(var i = 0; i < 4; i++) {
            await sut.CheckAsync();
        }

        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_closed_controller_is_opened_again_once() {
        _tabs.Add(new HerdrTab("w1:t1", "w1", "controlador"));
        _agents.Add(new HerdrAgent("w1:p1", "w1", "w1:t1", "claude", "idle", "", _root, false, TerminalId: "term_viejo"));
        var sut = CreateSut();
        await sut.CheckAsync();
        _tabs.Clear();
        _agents.Clear();

        await sut.CheckAsync();
        await sut.CheckAsync();
        _agents.Add(new HerdrAgent(_pane, "w2", "w2:t7", "claude", "idle", "", _root, false, "controlador", TerminalId: "term_ctl"));
        await sut.CheckAsync();
        await sut.CheckAsync();

        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), "controlador", It.IsAny<CancellationToken>()), Times.Once);
        _identity.TerminalId.Should().Be("term_ctl");
    }

    [Fact]
    public async Task A_pane_recycled_by_another_tab_does_not_count_as_the_controller() {
        var sut = CreateSut();
        await sut.CheckAsync();
        await sut.CheckAsync();
        _tabs.Clear();
        _tabs.Add(new HerdrTab("w2:t8", "w2", "ajena"));
        _agents.Add(new HerdrAgent(_pane, "w2", "w2:t8", "claude", "idle", "", _root, false, "ajena", TerminalId: "term_ajena"));

        await sut.CheckAsync();
        await sut.CheckAsync();

        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), "controlador", It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task A_tab_with_its_name_left_without_claude_gets_claude_back_in_its_own_pane_after_two_checks() {
        _tabs.Add(new HerdrTab("w2:t7", "w2", "controlador"));
        _panes.Add(new HerdrPane(_pane, "w2:t7", "w2", "", Control));
        var sut = CreateSut();

        await sut.CheckAsync();
        _herdr.Verify(x => x.StartAgentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        await sut.CheckAsync();

        _herdr.Verify(x => x.StartAgentAsync(_pane, "controlador", It.IsAny<CancellationToken>()), Times.Once);
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _herdr.Verify(x => x.CloseTabAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _identity.TerminalId.Should().Be("term_ctl");
    }

    [Fact]
    public async Task A_tab_with_its_name_where_claude_does_not_start_again_is_left_alone_and_another_is_opened() {
        _tabs.Add(new HerdrTab("w1:t1", "w1", "controlador"));
        _panes.Add(new HerdrPane("w1:p1", "w1:t1", "w1", "", Control + Path.DirectorySeparatorChar));
        _herdr.Setup(x => x.StartAgentAsync("w1:p1", It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HerdrException(HerdrErrorKind.Timeout, "la terminal no está en el prompt"));
        _herdr.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync("PS C:\\> vim notas.txt");
        var sut = CreateSut();

        await sut.CheckAsync();
        var delay = await sut.CheckAsync();

        _herdr.Verify(x => x.CloseTabAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), Path.Combine(_root, "control"), "controlador", It.IsAny<CancellationToken>()), Times.Once);
        _identity.TerminalId.Should().Be("term_ctl");
        delay.Should().Be(_interval);
    }

    [Fact]
    public async Task A_tab_with_its_name_whose_terminal_moved_out_of_the_folder_is_not_touched() {
        var elsewhere = Directory.CreateDirectory(Path.Combine(_root, "otro"));
        _tabs.Add(new HerdrTab("w1:t1", "w1", "controlador"));
        _panes.Add(new HerdrPane("w1:p1", "w1:t1", "w1", "", elsewhere.FullName));
        var sut = CreateSut();

        await sut.CheckAsync();
        await sut.CheckAsync();

        _herdr.Verify(x => x.StartAgentAsync("w1:p1", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _herdr.Verify(x => x.CloseTabAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), Control, "controlador", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_tab_where_claude_came_back_between_two_listings_is_taken_as_it_is() {
        _tabs.Add(new HerdrTab("w2:t7", "w2", "controlador"));
        _panes.Add(new HerdrPane(_pane, "w2:t7", "w2", "claude", Control));
        var sut = CreateSut();

        var opening = await sut.OpenNowAsync();

        opening.Session!.Agent.PaneId.Should().Be(_pane);
        _herdr.Verify(x => x.StartAgentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Hermes", "hermes")]
    [InlineData("Mi Asistente", "mi-asistente")]
    [InlineData("Señor_2", "se-or_2")]
    [InlineData("2 Bot", "controlador")]
    [InlineData("🤖", "controlador")]
    public void The_herdr_agent_name_is_a_slug_of_the_tab_name(string name, string agent) {
        HerdrControllerKeeper.AgentName(name).Should().Be(agent);
    }

    [Fact]
    public async Task Opening_now_does_not_wait_for_two_checks_and_returns_the_session() {
        var sut = CreateSut();

        var opening = await sut.OpenNowAsync();

        opening.Session!.Agent.TerminalId.Should().Be("term_ctl");
        opening.Problem.Should().BeNull();
        _herdr.Verify(x => x.CreateTabAsync("", Path.Combine(_root, "control"), "controlador", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Opening_now_starts_claude_again_in_a_tab_left_without_it() {
        _tabs.Add(new HerdrTab("w2:t7", "w2", "controlador"));
        _panes.Add(new HerdrPane(_pane, "w2:t7", "w2", "", Control));
        var sut = CreateSut();

        var opening = await sut.OpenNowAsync();

        opening.Session.Should().NotBeNull();
        _herdr.Verify(x => x.StartAgentAsync(_pane, "controlador", It.IsAny<CancellationToken>()), Times.Once);
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Opening_now_with_the_controller_already_open_opens_nothing() {
        _tabs.Add(new HerdrTab("w2:t7", "w2", "controlador"));
        _agents.Add(new HerdrAgent(_pane, "w2", "w2:t7", "claude", "idle", "", _root, false, TerminalId: "term_ctl"));
        var sut = CreateSut();

        var opening = await sut.OpenNowAsync();

        opening.Session!.Agent.PaneId.Should().Be(_pane);
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _herdr.Verify(x => x.StartAgentAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Opening_now_says_why_when_claude_does_not_start() {
        _screen = "Do you want to proceed?\n❯ 1. Yes\n  2. No";
        _herdr.Setup(x => x.StartAgentAsync(_pane, It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HerdrException(HerdrErrorKind.Timeout, "no quedó listo"));
        var sut = CreateSut();

        var opening = await sut.OpenNowAsync();

        opening.Session.Should().BeNull();
        opening.Problem.Should().Contain("no quedó listo");
        _herdr.Verify(x => x.CloseTabAsync("w2:t7", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Opening_now_with_the_controller_off_says_so_without_calling_herdr() {
        _options.Controller.Enabled = false;
        var sut = CreateSut();

        var opening = await sut.OpenNowAsync();

        opening.Session.Should().BeNull();
        opening.Problem.Should().Contain("Herdr:Controller:Enabled");
        _herdr.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task Without_a_configured_name_it_takes_the_name_of_the_bot() {
        _options.Controller.Name = " ";
        var profile = new Mock<IChatBotProfile>();
        profile.Setup(x => x.GetDisplayNameAsync(It.IsAny<CancellationToken>())).ReturnsAsync("Hermes");
        _botProfiles.Add(profile.Object);
        var sut = CreateSut();

        await sut.CheckAsync();
        await sut.CheckAsync();

        _herdr.Verify(x => x.CreateTabAsync("", Path.Combine(_root, "control"), "Hermes", It.IsAny<CancellationToken>()), Times.Once);
        _herdr.Verify(x => x.StartAgentAsync(_pane, "hermes", It.IsAny<CancellationToken>()), Times.Once);
        _identity.Name.Should().Be("Hermes");
        profile.Verify(x => x.GetDisplayNameAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_configured_name_wins_over_the_name_of_the_bot() {
        var profile = new Mock<IChatBotProfile>();
        profile.Setup(x => x.GetDisplayNameAsync(It.IsAny<CancellationToken>())).ReturnsAsync("Hermes");
        _botProfiles.Add(profile.Object);
        var sut = CreateSut();

        await sut.CheckAsync();

        _identity.Name.Should().Be("controlador");
        profile.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_bot_name_that_is_not_a_valid_tab_name_disables_the_controller_with_one_error() {
        _options.Controller.Name = "";
        var profile = new Mock<IChatBotProfile>();
        profile.Setup(x => x.GetDisplayNameAsync(It.IsAny<CancellationToken>())).ReturnsAsync("🤖 Bot!");
        _botProfiles.Add(profile.Object);
        var sut = CreateSut();

        await sut.CheckAsync();
        await sut.CheckAsync();

        _herdr.VerifyNoOtherCalls();
        _identity.Active.Should().BeFalse();
        _logger.Entries.Where(e => e.Level == LogLevel.Error).Should().ContainSingle().Which.Message.Should().Contain("«🤖 Bot!»").And.Contain("Herdr:Controller:Name");
    }

    [Fact]
    public async Task When_telegram_does_not_give_the_bot_name_it_retries_on_the_next_check() {
        _options.Controller.Name = "";
        var fail = true;
        var profile = new Mock<IChatBotProfile>();
        profile.Setup(x => x.GetDisplayNameAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => fail ? throw new HttpRequestException("sin red") : "Hermes");
        _botProfiles.Add(profile.Object);
        var sut = CreateSut();

        await sut.CheckAsync();
        var whileFailing = _identity.Active;
        fail = false;
        await sut.CheckAsync();

        whileFailing.Should().BeFalse();
        _identity.Active.Should().BeTrue();
        _identity.Name.Should().Be("Hermes");
        _logger.Entries.Where(e => e.Level == LogLevel.Error).Should().ContainSingle().Which.Message.Should().Contain("sin red");
    }

    [Fact]
    public async Task Without_a_configured_name_or_a_bot_the_controller_stays_off() {
        _options.Controller.Name = "";
        var sut = CreateSut();

        var opening = await sut.OpenNowAsync();

        opening.Problem.Should().Contain("no hay un bot de Telegram");
        _herdr.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("..")]
    [InlineData("control/../..")]
    [InlineData(@"C:\Windows")]
    [InlineData("no-existe")]
    public async Task A_folder_outside_the_root_or_missing_is_refused_with_one_error_and_no_herdr_calls(string folder) {
        _options.Controller.Folder = folder;
        var sut = CreateSut();

        for(var i = 0; i < 3; i++) {
            await sut.CheckAsync();
        }

        _herdr.VerifyNoOtherCalls();
        _logger.Entries.Where(e => e.Level == LogLevel.Error).Should().ContainSingle().Which.Message.Should().Contain("Herdr:Controller:Folder");
    }

    [Fact]
    public async Task Only_a_valid_enabled_controller_makes_a_tab_with_its_name_count_as_the_controller() {
        var named = new HerdrAgent("w1:p1", "w1", "w1:t1", "claude", "idle", "", _root, false, "controlador", TerminalId: "term_viejo");
        var sessionManagerOptions = new HerdrControllerOptions { Enabled = true };
        _options.Controller.Folder = "..";
        var sut = CreateSut();
        _identity.Active = true;
        _identity.TerminalId = "term_viejo";

        await sut.CheckAsync();
        var whileMisconfigured = _identity.Matches(named, "controlador", sessionManagerOptions);
        _options.Controller.Folder = "control";
        await sut.CheckAsync();
        var whileValid = _identity.Matches(named, "controlador", sessionManagerOptions);
        _options.Controller.Enabled = false;
        await sut.CheckAsync();
        var whileDisabled = _identity.Matches(named, "controlador", sessionManagerOptions);

        whileMisconfigured.Should().BeFalse();
        whileValid.Should().BeTrue();
        whileDisabled.Should().BeFalse();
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

            _options.Controller.Folder = "atajo";
            var sut = CreateSut();
            await sut.CheckAsync();
            await sut.CheckAsync();

            _herdr.VerifyNoOtherCalls();
            _logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error).Which.Message.Should().Contain("fuera de Herdr:AllowedRootPath");
        } finally {
            outside.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Without_herdr_it_backs_off_logs_once_per_outage_and_once_on_recovery() {
        var fail = true;
        _herdr.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => fail ? throw new HerdrException(HerdrErrorKind.NotRunning, "herdr no responde") : _agents.ToList());
        _tabs.Add(new HerdrTab("w1:t1", "w1", "controlador"));
        _agents.Add(new HerdrAgent("w1:p1", "w1", "w1:t1", "claude", "idle", "", _root, false));
        var sut = CreateSut();

        var delays = new List<TimeSpan>();
        for(var i = 0; i < 7; i++) {
            delays.Add(await sut.CheckAsync());
        }

        fail = false;
        var recovered = await sut.CheckAsync();
        await sut.CheckAsync();

        delays.Should().Equal(Minutes(2), Minutes(4), Minutes(8), Minutes(16), Minutes(30), Minutes(30), Minutes(30));
        recovered.Should().Be(_interval);
        _logger.Entries.Where(e => e.Level == LogLevel.Error).Should().ContainSingle().Which.Message.Should().Contain("herdr no responde");
        _logger.Entries.Where(e => e.Level == LogLevel.Information).Should().ContainSingle().Which.Message.Should().Contain("volvió");
    }

    [Fact]
    public async Task A_failed_check_between_two_misses_does_not_count_as_two_misses_in_a_row() {
        var fail = false;
        _herdr.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => fail ? throw new HerdrException(HerdrErrorKind.NotRunning, "herdr no responde") : _agents.ToList());
        var sut = CreateSut();

        await sut.CheckAsync();
        fail = true;
        await sut.CheckAsync();
        fail = false;
        await sut.CheckAsync();
        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        await sut.CheckAsync();

        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), "controlador", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task When_claude_does_not_start_it_answers_no_other_prompt_closes_the_tab_it_opened_and_backs_off() {
        _screen = "Do you want to proceed?\n❯ 1. Yes\n  2. No";
        _herdr.Setup(x => x.StartAgentAsync(_pane, It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HerdrException(HerdrErrorKind.Timeout, "no quedó listo"));
        var sut = CreateSut();

        await sut.CheckAsync();
        var delay = await sut.CheckAsync();

        _keys.Should().BeEmpty();
        _herdr.Verify(x => x.CloseTabAsync("w2:t7", It.IsAny<CancellationToken>()), Times.Once);
        delay.Should().Be(Minutes(2));
        _identity.TerminalId.Should().BeEmpty();
    }

    [Fact]
    public async Task Disabled_it_never_calls_herdr() {
        _options.Controller.Enabled = false;
        var sut = CreateSut();

        await sut.CheckAsync();
        await sut.CheckAsync();
        _options.Controller.Enabled = true;
        _options.Enabled = false;
        await sut.CheckAsync();

        _herdr.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task It_does_not_need_AllowCreateSessions() {
        _options.AllowCreateSessions.Should().BeFalse();
        var sut = CreateSut();

        await sut.CheckAsync();
        await sut.CheckAsync();

        _herdr.Verify(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), "controlador", It.IsAny<CancellationToken>()), Times.Once);
    }

    public void Dispose() {
        if(Directory.Exists(_root)) {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string Control => Path.Combine(_root, "control");

    private static TimeSpan Minutes(int minutes) => TimeSpan.FromMinutes(minutes);

    private HerdrControllerKeeper CreateSut() {
        var services = new ServiceCollection();
        services.AddScoped(_ => _sessions.Object);
        return new HerdrControllerKeeper(
            _herdr.Object,
            new ClaudeSessionLauncher(_herdr.Object, TimeProvider.System, NullLogger<ClaudeSessionLauncher>.Instance) { PollInterval = TimeSpan.FromMilliseconds(5) },
            _identity,
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            _topics.Object,
            _botProfiles,
            new StaticOptions<HerdrSessionsOptions>(_options),
            TimeProvider.System,
            _logger) { SessionWaitInterval = TimeSpan.Zero };
    }

    private sealed class RecordingLogger<T> : ILogger<T> {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
            lock(Entries) {
                Entries.Add((logLevel, formatter(state, exception)));
            }
        }
    }
}
