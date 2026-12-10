using FluentAssertions;
using IAConector.Application.Modules.HerdrSessions;
using Maxxa.Shared.Abstractions.Herdr;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrActivityTrackerTests {

    private static readonly IReadOnlySet<string> NoDelegations = new HashSet<string>();

    private readonly HerdrActivityTracker _tracker = new();

    private static HerdrSession Session(string paneId, string status, long seq, string name = "", string label = "") {
        return new HerdrSession(1, new HerdrAgent(paneId, "w1", "w1:t1", "claude", status, "Título", @"C:\src", false, name, seq), label);
    }

    private IReadOnlyList<HerdrActivityEvent> Observe(params HerdrSession[] sessions) {
        return _tracker.Observe(sessions, NoDelegations, []);
    }

    [Fact]
    public void Observe_FirstTick_OnlyTakesTheBaselineSoRestartingDoesNotFloodNotifications() {
        Observe(Session("w1:p1", "done", 5), Session("w1:p2", "blocked", 3)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_WorkingThenDone_ReportsFinished() {
        Observe(Session("w1:p1", "working", 5));

        var events = Observe(Session("w1:p1", "done", 6));

        events.Should().ContainSingle().Which.Kind.Should().Be(HerdrActivityKind.Finished);
    }

    [Fact]
    public void Observe_WorkingThenIdle_ReportsFinished() {
        Observe(Session("w1:p1", "working", 5));

        Observe(Session("w1:p1", "idle", 6)).Should().ContainSingle().Which.Kind.Should().Be(HerdrActivityKind.Finished);
    }

    [Fact]
    public void Observe_WorkingThenBlocked_ReportsWaitingInputOnce() {
        Observe(Session("w1:p1", "working", 5));

        Observe(Session("w1:p1", "blocked", 6)).Should().ContainSingle().Which.Kind.Should().Be(HerdrActivityKind.WaitingInput);
        Observe(Session("w1:p1", "blocked", 6)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_BlockedAgainAfterAnotherQuestionBetweenTicks_ReportsWaitingInputAgain() {
        Observe(Session("w1:p1", "working", 5));
        Observe(Session("w1:p1", "blocked", 6));

        Observe(Session("w1:p1", "blocked", 8)).Should().ContainSingle().Which.Kind.Should().Be(HerdrActivityKind.WaitingInput);
    }

    [Fact]
    public void Observe_WholeTurnBetweenTwoTicks_ReportsFinishedFromTheStateSequence() {
        Observe(Session("w1:p1", "done", 5));

        Observe(Session("w1:p1", "done", 7)).Should().ContainSingle().Which.Kind.Should().Be(HerdrActivityKind.Finished);
    }

    [Fact]
    public void Observe_DoneBecomesIdleBecauseSomeoneLookedAtIt_ReportsNothing() {
        Observe(Session("w1:p1", "done", 5));

        Observe(Session("w1:p1", "idle", 6)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_StillWorking_ReportsNothing() {
        Observe(Session("w1:p1", "working", 5));

        Observe(Session("w1:p1", "working", 9)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_PaneWithActiveDelegation_StaysSilentBecauseTheDelegationAlreadyNotifies() {
        var delegated = new HashSet<string> { "w1:p1" };
        _tracker.Observe([Session("w1:p1", "working", 5)], delegated, []);

        _tracker.Observe([Session("w1:p1", "blocked", 6)], delegated, []).Should().BeEmpty();
    }

    [Fact]
    public void Observe_TickRightAfterTheDelegationEnded_StaysSilentToAvoidADuplicateFinishedNotice() {
        var delegated = new HashSet<string> { "w1:p1" };
        _tracker.Observe([Session("w1:p1", "working", 5)], delegated, []);

        Observe(Session("w1:p1", "done", 6)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_IgnoredByAgentNameOrTabLabel_ReportsNothing() {
        _tracker.Observe([Session("w1:p1", "working", 5, name: "locator"), Session("w1:p2", "working", 5, label: "Soportes")], NoDelegations, ["locator", "soportes"]);

        _tracker.Observe([Session("w1:p1", "done", 6, name: "locator"), Session("w1:p2", "done", 6, label: "Soportes")], NoDelegations, ["locator", "soportes"])
            .Should().BeEmpty();
    }

    [Fact]
    public void Observe_NewPaneAfterTheBaseline_ReportsNothingUntilItChanges() {
        Observe(Session("w1:p1", "idle", 5));

        Observe(Session("w1:p1", "idle", 5), Session("w1:p9", "done", 2)).Should().BeEmpty();
        Observe(Session("w1:p1", "idle", 5), Session("w1:p9", "working", 3)).Should().BeEmpty();
        Observe(Session("w1:p1", "idle", 5), Session("w1:p9", "done", 4)).Should().ContainSingle().Which.Session.Agent.PaneId.Should().Be("w1:p9");
    }
}
