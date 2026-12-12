using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using IAConector.Abstractions.Herdr;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrSessionManagerTests {

    private const string _root = @"C:\Users\dev\source";

    private readonly Mock<IHerdrClient> _herdrClientMock = new();
    private readonly HerdrCreatedSessionRegistry _createdSessions = new();
    private readonly HerdrControllerIdentity _controller = new();

    private HerdrSessionManager CreateSut(Action<HerdrSessionsOptions>? configure = null) {
        var options = new HerdrSessionsOptions { Enabled = true, AllowedRootPath = _root, DefaultReadLines = 40, MaxReadLines = 200, MaxReadChars = 3500 };
        configure?.Invoke(options);
        return new HerdrSessionManager(_herdrClientMock.Object, Microsoft.Extensions.Options.Options.Create(options), _createdSessions, _controller);
    }

    private static HerdrAgent Agent(string paneId, string cwd, string workspaceId = "w1", string tabId = "w1:t1", string status = "idle") {
        return new HerdrAgent(paneId, workspaceId, tabId, "claude", status, $"Sesión {paneId}", cwd, false);
    }

    private void SetupAgents(params HerdrAgent[] agents) {
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(agents);
    }

    [Fact]
    public async Task ListAsync_FiltersOutSessionsOutsideRoot() {
        SetupAgents(
            Agent("w1:p1", @"C:\Users\dev\source\repos"),
            Agent("w1:p2", @"C:\Users\dev"),
            Agent("w1:p3", @"C:\Users\dev\sourcecode"),
            Agent("w1:p4", _root));

        var sessions = await CreateSut().ListAsync();

        sessions.Select(s => s.Agent.PaneId).Should().BeEquivalentTo(["w1:p1", "w1:p4"]);
    }

    [Fact]
    public async Task ListAsync_AsksForTabsAndWorkspacesTogetherOnceAgentsAreListed() {
        var tabs = new TaskCompletionSource<IReadOnlyList<HerdrTab>>();
        SetupAgents(Agent("w1:p1", _root));
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).Returns(tabs.Task);
        _herdrClientMock.Setup(x => x.ListWorkspacesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new HerdrWorkspace("w1", "Generic")]);

        var listing = CreateSut().ListAsync();
        _herdrClientMock.Verify(x => x.ListWorkspacesAsync(It.IsAny<CancellationToken>()), Times.Once);
        tabs.SetResult([new HerdrTab("w1:t1", "w1", "Prueba")]);
        var sessions = await listing;

        sessions.Single().TabLabel.Should().Be("Prueba");
        sessions.Single().WorkspaceLabel.Should().Be("Generic");
    }

    [Fact]
    public async Task ListAsync_WhenAgentListingFails_DoesNotListTabsOrWorkspaces() {
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HerdrException(HerdrErrorKind.NotRunning, "herdr no está corriendo."));

        var act = () => CreateSut().ListAsync();

        await act.Should().ThrowAsync<HerdrException>().WithMessage("herdr no está corriendo.");
        _herdrClientMock.Verify(x => x.ListTabsAsync(It.IsAny<CancellationToken>()), Times.Never);
        _herdrClientMock.Verify(x => x.ListWorkspacesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ListAsync_OrdersByWorkspaceAndTabAndNumbersFromOne() {
        SetupAgents(
            Agent("w5:p1", _root, "w5", "w5:t1"),
            Agent("w3:p2", _root, "w3", "w3:t2"),
            Agent("w3:p1", _root, "w3", "w3:t1"));

        var sessions = await CreateSut().ListAsync();

        sessions.Select(s => (s.Number, s.Agent.PaneId)).Should().Equal((1, "w3:p1"), (2, "w3:p2"), (3, "w5:p1"));
    }

    [Fact]
    public async Task ListAsync_MarksWritableByTabLabelAgentNameOrCreatedSession() {
        SetupAgents(
            Agent("w1:p1", _root, tabId: "w1:t1"),
            Agent("w1:p2", _root, tabId: "w1:t2") with { Name = "prueba" },
            Agent("w1:p3", _root, tabId: "w1:t3"),
            Agent("w1:p4", _root, tabId: "w1:t4"));
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new HerdrTab("w1:t1", "w1", "Prueba"),
            new HerdrTab("w1:t2", "w1", "Trabajo"),
            new HerdrTab("w1:t3", "w1", "Soportes"),
            new HerdrTab("w1:t4", "w1", "Nueva")
        ]);
        _createdSessions.Add("w1:p4");

        var sessions = await CreateSut(o => { o.WritableMode = HerdrWritableMode.Names; o.WritableSessionNames = ["prueba"]; }).ListAsync();

        sessions.Select(s => (s.Agent.PaneId, s.TabLabel, s.Writable)).Should().Equal(
            ("w1:p1", "Prueba", true),
            ("w1:p2", "Trabajo", true),
            ("w1:p3", "Soportes", false),
            ("w1:p4", "Nueva", true));
    }

    [Fact]
    public async Task ListAsync_InNamesModeWithNoNames_OnlyTheControllerIsWritable_ByNameOrByItsTerminal() {
        SetupAgents(
            Agent("w1:p1", _root, tabId: "w1:t1"),
            Agent("w1:p2", _root, tabId: "w1:t2") with { TerminalId = "term_c" },
            Agent("w1:p3", _root, tabId: "w1:t3"),
            Agent("w1:p4", _root, tabId: "w1:t4") with { Name = "controlador" });
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new HerdrTab("w1:t1", "w1", " Controlador "),
            new HerdrTab("w1:t2", "w1", "renombrada"),
            new HerdrTab("w1:t3", "w1", "otra"),
            new HerdrTab("w1:t4", "w1", "4")
        ]);
        _controller.TerminalId = "term_c";
        _controller.Active = true;

        var sessions = await CreateSut(o => { o.WritableMode = HerdrWritableMode.Names; o.Controller = new HerdrControllerOptions { Enabled = true }; }).ListAsync();

        sessions.Select(s => (s.Agent.PaneId, s.Writable)).Should().Equal(("w1:p1", true), ("w1:p2", true), ("w1:p3", false), ("w1:p4", true));
    }

    [Fact]
    public async Task ListAsync_WhileTheControllerIsNotActive_ATabWithItsNameIsNotWritableInNamesMode() {
        SetupAgents(Agent("w1:p1", _root, tabId: "w1:t1") with { Name = "controlador" });
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new HerdrTab("w1:t1", "w1", "controlador")]);

        var sessions = await CreateSut(o => { o.WritableMode = HerdrWritableMode.Names; o.Controller = new HerdrControllerOptions { Enabled = true }; }).ListAsync();

        sessions.Single().Writable.Should().BeFalse();
    }

    [Fact]
    public async Task ListAsync_WithTheControllerOff_ATabWithItsNameIsNotWritableInNamesMode() {
        SetupAgents(Agent("w1:p1", _root, tabId: "w1:t1"));
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new HerdrTab("w1:t1", "w1", "controlador")]);

        var sessions = await CreateSut(o => o.WritableMode = HerdrWritableMode.Names).ListAsync();

        sessions.Single().Writable.Should().BeFalse();
    }

    [Fact]
    public async Task ListAsync_InNamesMode_WhenTabsCannotBeRead_StillListsSessionsAsReadOnly() {
        SetupAgents(Agent("w1:p1", _root));
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("sin tabs"));

        var sessions = await CreateSut(o => { o.WritableMode = HerdrWritableMode.Names; o.WritableSessionNames = ["prueba"]; }).ListAsync();

        sessions.Should().ContainSingle().Which.Writable.Should().BeFalse();
    }

    [Fact]
    public async Task ListAsync_InAllMode_MarksEveryClaudeSessionWritableRegardlessOfTabName() {
        SetupAgents(
            Agent("w1:p1", _root, tabId: "w1:t1"),
            Agent("w6:p1", _root, "w6", "w6:t1"),
            Agent("w1:p3", _root, tabId: "w1:t3") with { Agent = "codex" });
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new HerdrTab("w1:t1", "w1", "Soportes"),
            new HerdrTab("w6:t1", "w6", "1"),
            new HerdrTab("w1:t3", "w1", "Otro agente")
        ]);

        var sessions = await CreateSut(o => { o.WritableMode = HerdrWritableMode.All; o.WritableSessionNames = ["prueba"]; }).ListAsync();

        sessions.Select(s => (s.Agent.PaneId, s.Writable)).Should().Equal(
            ("w1:p1", true),
            ("w1:p3", false),
            ("w6:p1", true));
    }

    [Fact]
    public async Task ListAsync_InAllMode_WhenTabsCannotBeRead_ClaudeSessionsStayWritable() {
        SetupAgents(Agent("w1:p1", _root));
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("sin tabs"));

        var sessions = await CreateSut(o => o.WritableMode = HerdrWritableMode.All).ListAsync();

        sessions.Should().ContainSingle().Which.Writable.Should().BeTrue();
    }

    [Fact]
    public async Task ListAsync_ByDefault_NoSessionIsWritableUntilItIsNamed() {
        SetupAgents(Agent("w1:p1", _root, tabId: "w1:t1"), Agent("w1:p2", _root, tabId: "w1:t2"));
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new HerdrTab("w1:t1", "w1", "Soportes"),
            new HerdrTab("w1:t2", "w1", "controlador")
        ]);

        var sessions = await CreateSut().ListAsync();

        sessions.Should().HaveCount(2).And.OnlyContain(s => !s.Writable);
    }

    [Fact]
    public async Task ListAsync_WithoutAllowedRoot_ReturnsEmptyWithoutCallingHerdr() {
        var sessions = await CreateSut(o => o.AllowedRootPath = "").ListAsync();

        sessions.Should().BeEmpty();
        _herdrClientMock.Verify(x => x.ListAgentsAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("2")]
    [InlineData("W1:P2")]
    public async Task ReadAsync_FindsSessionByNumberOrPaneId(string selector) {
        SetupAgents(Agent("w1:p1", _root), Agent("w1:p2", _root));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", 40, HerdrReadSource.History, It.IsAny<CancellationToken>())).ReturnsAsync("pantalla\n\n");

        var reading = await CreateSut().ReadAsync(selector, null);

        reading.Should().NotBeNull();
        reading!.Session.Agent.PaneId.Should().Be("w1:p2");
        reading.Text.Should().Be("pantalla");
        reading.Truncated.Should().BeFalse();
    }

    [Fact]
    public async Task ReadAsync_ClampsRequestedLinesToMax() {
        SetupAgents(Agent("w1:p1", _root));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", 200, HerdrReadSource.History, It.IsAny<CancellationToken>())).ReturnsAsync("ok");

        var reading = await CreateSut().ReadAsync("1", 5000);

        reading!.Lines.Should().Be(200);
    }

    [Fact]
    public async Task ReadAsync_WhenTextTooLong_KeepsTheEnd() {
        SetupAgents(Agent("w1:p1", _root));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", 40, HerdrReadSource.History, It.IsAny<CancellationToken>())).ReturnsAsync("inicio-final");

        var reading = await CreateSut(o => o.MaxReadChars = 5).ReadAsync("1", null);

        reading!.Text.Should().Be("final");
        reading.Truncated.Should().BeTrue();
    }

    [Fact]
    public async Task ReadAsync_StripsAgentChrome() {
        SetupAgents(Agent("w1:p1", _root));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", 40, HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ReturnsAsync("respuesta\n──────────────\n❯ \n──────────────\nbarra de estado");

        var reading = await CreateSut().ReadAsync("1", null);

        reading!.Text.Should().Be("respuesta");
    }

    // herdr rechaza leer historial de un agente que está trabajando; solo deja leer lo visible.
    [Fact]
    public async Task ReadAsync_WhenAgentIsWorking_ReadsVisibleScreen() {
        SetupAgents(Agent("w1:p1", _root, status: "working"));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", 40, HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync("en curso");

        var reading = await CreateSut().ReadAsync("1", null);

        reading!.Text.Should().Be("en curso");
    }

    [Fact]
    public async Task BuildRadarAsync_ReturnsRecapAndShortTailPerSession() {
        SetupAgents(Agent("w1:p1", _root), Agent("w1:p2", _root));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", 60, HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ReturnsAsync("l1\nl2\nl3\n※ recap: Arreglando el webhook de saldo\n──────────────\n❯ \n──────────────\nestado");
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", 60, HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ReturnsAsync("solo texto");

        var radar = await CreateSut(o => o.RadarTailLines = 2).BuildRadarAsync();

        radar.Should().HaveCount(2);
        radar[0].Recap.Should().Be("Arreglando el webhook de saldo");
        radar[0].Tail.Should().Be("l3\n※ recap: Arreglando el webhook de saldo");
        radar[1].Recap.Should().BeNull();
        radar[1].Tail.Should().Be("solo texto");
    }

    [Fact]
    public async Task BuildRadarAsync_WhenOneSessionFails_KeepsTheRest() {
        SetupAgents(Agent("w1:p1", _root), Agent("w1:p2", _root));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", 60, HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("herdr no respondió"));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", 60, HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ReturnsAsync("ok");

        var radar = await CreateSut().BuildRadarAsync();

        radar[0].Tail.Should().Contain("no se pudo leer").And.Contain("herdr no respondió");
        radar[1].Tail.Should().Be("ok");
    }

    [Fact]
    public async Task ReadAsync_SessionOutsideRoot_ReturnsNullAndDoesNotRead() {
        SetupAgents(Agent("w1:p1", @"C:\Users\dev\.ssh"));

        var reading = await CreateSut().ReadAsync("w1:p1", null);

        reading.Should().BeNull();
        _herdrClientMock.Verify(x => x.ReadAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ListAsync_TakesTheWorkspaceNameFromHerdr() {
        SetupAgents(Agent("w3:p1", _root, "w3", "w3:t1"), Agent("w8:p1", _root, "w8", "w8:t1"));
        _herdrClientMock.Setup(x => x.ListWorkspacesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new HerdrWorkspace("w3", "Generic")]);

        var sessions = await CreateSut().ListAsync();

        sessions.Select(s => s.WorkspaceLabel).Should().Equal("Generic", "");
    }

    [Fact]
    public async Task ListAsync_WhenHerdrCannotListWorkspaces_LeavesTheWorkspaceNameUnknown() {
        SetupAgents(Agent("w3:p1", _root, "w3", "w3:t1"));
        _herdrClientMock.Setup(x => x.ListWorkspacesAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("herdr no responde"));

        var sessions = await CreateSut().ListAsync();

        sessions.Should().ContainSingle().Which.WorkspaceLabel.Should().BeNull();
    }
}
