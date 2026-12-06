using FluentAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using Maxxa.Shared.Abstractions.Herdr;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrSessionManagerTests {

    private const string Root = @"C:\Users\dev\source";

    private readonly Mock<IHerdrClient> _herdrClientMock = new();

    private HerdrSessionManager CreateSut(Action<HerdrSessionsOptions>? configure = null) {
        var options = new HerdrSessionsOptions { Enabled = true, AllowedRootPath = Root, DefaultReadLines = 40, MaxReadLines = 200, MaxReadChars = 3500 };
        configure?.Invoke(options);
        return new HerdrSessionManager(_herdrClientMock.Object, Microsoft.Extensions.Options.Options.Create(options));
    }

    private static HerdrAgent Agent(string paneId, string cwd, string workspaceId = "w1", string tabId = "w1:t1") {
        return new HerdrAgent(paneId, workspaceId, tabId, "claude", "idle", $"Sesión {paneId}", cwd, false);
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
            Agent("w1:p4", Root));

        var sessions = await CreateSut().ListAsync();

        sessions.Select(s => s.Agent.PaneId).Should().BeEquivalentTo(["w1:p1", "w1:p4"]);
    }

    [Fact]
    public async Task ListAsync_OrdersByWorkspaceAndTabAndNumbersFromOne() {
        SetupAgents(
            Agent("w5:p1", Root, "w5", "w5:t1"),
            Agent("w3:p2", Root, "w3", "w3:t2"),
            Agent("w3:p1", Root, "w3", "w3:t1"));

        var sessions = await CreateSut().ListAsync();

        sessions.Select(s => (s.Number, s.Agent.PaneId)).Should().Equal((1, "w3:p1"), (2, "w3:p2"), (3, "w5:p1"));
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
        SetupAgents(Agent("w1:p1", Root), Agent("w1:p2", Root));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", 40, It.IsAny<CancellationToken>())).ReturnsAsync("pantalla\n\n");

        var reading = await CreateSut().ReadAsync(selector, null);

        reading.Should().NotBeNull();
        reading!.Session.Agent.PaneId.Should().Be("w1:p2");
        reading.Text.Should().Be("pantalla");
        reading.Truncated.Should().BeFalse();
    }

    [Fact]
    public async Task ReadAsync_ClampsRequestedLinesToMax() {
        SetupAgents(Agent("w1:p1", Root));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", 200, It.IsAny<CancellationToken>())).ReturnsAsync("ok");

        var reading = await CreateSut().ReadAsync("1", 5000);

        reading!.Lines.Should().Be(200);
    }

    [Fact]
    public async Task ReadAsync_WhenTextTooLong_KeepsTheEnd() {
        SetupAgents(Agent("w1:p1", Root));
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", 40, It.IsAny<CancellationToken>())).ReturnsAsync("inicio-final");

        var reading = await CreateSut(o => o.MaxReadChars = 5).ReadAsync("1", null);

        reading!.Text.Should().Be("final");
        reading.Truncated.Should().BeTrue();
    }

    [Fact]
    public async Task ReadAsync_SessionOutsideRoot_ReturnsNullAndDoesNotRead() {
        SetupAgents(Agent("w1:p1", @"C:\Users\dev\.ssh"));

        var reading = await CreateSut().ReadAsync("w1:p1", null);

        reading.Should().BeNull();
        _herdrClientMock.Verify(x => x.ReadAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
