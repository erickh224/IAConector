using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Herdr;

namespace IAConector.Tests.Modules.HerdrSessions;

public class HerdrActivityTrackerTests {

    private static readonly IReadOnlySet<string> _noDelegations = new HashSet<string>();

    private static readonly TimeSpan _slowTick = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _fastTick = TimeSpan.FromSeconds(5);

    private readonly HerdrActivityTracker _tracker = new();
    private DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    private static HerdrSession Session(string paneId, string status, long seq, string name = "", string label = "") {
        return new HerdrSession(1, new HerdrAgent(paneId, "w1", "w1:t1", "claude", status, "Título", @"C:\src", false, name, seq), label);
    }

    private IReadOnlyList<HerdrActivityEvent> Observe(params HerdrSession[] sessions) {
        return ObserveAfter(_slowTick, sessions);
    }

    private IReadOnlyList<HerdrActivityEvent> ObserveAfter(TimeSpan elapsed, params HerdrSession[] sessions) {
        _now += elapsed;
        return _tracker.Observe(sessions, _noDelegations, [], _now);
    }

    [Fact]
    public void Observe_FirstTick_OnlyTakesTheBaselineSoRestartingDoesNotFloodNotifications() {
        Observe(Session("w1:p1", "done", 5), Session("w1:p2", "blocked", 3)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_WorkingThenDoneOnTwoTicks_ReportsFinishedOnTheSecond() {
        Observe(Session("w1:p1", "working", 5));

        Observe(Session("w1:p1", "done", 6)).Should().BeEmpty();
        var events = Observe(Session("w1:p1", "done", 6));

        events.Should().ContainSingle().Which.Kind.Should().Be(HerdrActivityKind.Finished);
    }

    [Fact]
    public void Observe_WorkingThenIdleOnTwoTicks_ReportsFinishedOnTheSecond() {
        Observe(Session("w1:p1", "working", 5));

        Observe(Session("w1:p1", "idle", 6)).Should().BeEmpty();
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
        _tracker.Observe([Session("w1:p1", "working", 5)], delegated, [], _now);

        _tracker.Observe([Session("w1:p1", "blocked", 6)], delegated, [], _now + _slowTick).Should().BeEmpty();
    }

    [Fact]
    public void Observe_TickRightAfterTheDelegationEnded_StaysSilentToAvoidADuplicateFinishedNotice() {
        var delegated = new HashSet<string> { "w1:p1" };
        _tracker.Observe([Session("w1:p1", "working", 5)], delegated, [], _now);

        Observe(Session("w1:p1", "done", 6)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_IgnoredByAgentNameOrTabLabel_ReportsNothing() {
        _tracker.Observe([Session("w1:p1", "working", 5, name: "locator"), Session("w1:p2", "working", 5, label: "Soportes")], _noDelegations, ["locator", "soportes"], _now);

        _tracker.Observe([Session("w1:p1", "done", 6, name: "locator"), Session("w1:p2", "done", 6, label: "Soportes")], _noDelegations, ["locator", "soportes"], _now + _slowTick)
            .Should().BeEmpty();
    }

    [Fact]
    public void Observe_IdleForAnInstantBetweenToolsOnFastTicks_ReportsNothing() {
        Observe(Session("w1:p1", "working", 5));
        ObserveAfter(_fastTick, Session("w1:p1", "working", 5));

        ObserveAfter(_fastTick, Session("w1:p1", "idle", 6)).Should().BeEmpty();
        ObserveAfter(_fastTick, Session("w1:p1", "working", 7)).Should().BeEmpty();
        ObserveAfter(_fastTick, Session("w1:p1", "working", 7)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_DoneOnFastTicks_ReportsFinishedOnceItHeldEightSeconds() {
        Observe(Session("w1:p1", "working", 5));
        ObserveAfter(_fastTick, Session("w1:p1", "working", 5));

        ObserveAfter(_fastTick, Session("w1:p1", "done", 6)).Should().BeEmpty();
        ObserveAfter(_fastTick, Session("w1:p1", "done", 6)).Should().BeEmpty();
        ObserveAfter(_fastTick, Session("w1:p1", "done", 6)).Should().ContainSingle().Which.Kind.Should().Be(HerdrActivityKind.Finished);
        ObserveAfter(_fastTick, Session("w1:p1", "done", 6)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_DoneSeenAndTurnedIdleWhileSettling_StillReportsFinishedOnce() {
        Observe(Session("w1:p1", "working", 5));
        ObserveAfter(_fastTick, Session("w1:p1", "working", 5));

        ObserveAfter(_fastTick, Session("w1:p1", "done", 6)).Should().BeEmpty();
        ObserveAfter(_fastTick, Session("w1:p1", "idle", 7)).Should().BeEmpty();
        ObserveAfter(_fastTick, Session("w1:p1", "idle", 7)).Should().ContainSingle().Which.Kind.Should().Be(HerdrActivityKind.Finished);
        ObserveAfter(_fastTick, Session("w1:p1", "idle", 7)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_IdleForAnInstantCaughtBySlowTicks_ReportsNothing() {
        var slowTick = TimeSpan.FromSeconds(8.5);
        Observe(Session("w1:p1", "working", 5));

        ObserveAfter(slowTick, Session("w1:p1", "idle", 6)).Should().BeEmpty();
        ObserveAfter(slowTick, Session("w1:p1", "working", 7)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_SessionGoneWhileItsFinishSettles_ReportsFinishedWithTheLastSessionSeen() {
        Observe(Session("w1:p1", "working", 5), Session("w1:p2", "idle", 3));
        ObserveAfter(_fastTick, Session("w1:p1", "done", 6), Session("w1:p2", "idle", 3));

        var events = ObserveAfter(_fastTick, Session("w1:p2", "idle", 3));

        var finished = events.Should().ContainSingle().Subject;
        finished.Kind.Should().Be(HerdrActivityKind.Finished);
        finished.Session.Agent.PaneId.Should().Be("w1:p1");
        finished.Session.Agent.Status.Should().Be("done");
        ObserveAfter(_fastTick, Session("w1:p2", "idle", 3)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_SessionGoneWhileIdle_ReportsNothing() {
        Observe(Session("w1:p1", "idle", 5), Session("w1:p2", "idle", 3));

        ObserveAfter(_fastTick, Session("w1:p2", "idle", 3)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_SessionDelegatedWhileItsFinishSettles_ReportsNothingBecauseTheDelegationNotifies() {
        Observe(Session("w1:p1", "working", 5));
        ObserveAfter(_fastTick, Session("w1:p1", "done", 6));

        _now += _fastTick;
        _tracker.Observe([Session("w1:p1", "working", 7)], new HashSet<string> { "w1:p1" }, [], _now).Should().BeEmpty();
        ObserveAfter(_fastTick, Session("w1:p1", "done", 8)).Should().BeEmpty();
        ObserveAfter(_fastTick, Session("w1:p1", "done", 8)).Should().BeEmpty();
    }

    [Fact]
    public void Observe_BlockedOnFastTicks_ReportsWaitingInputRightAway() {
        Observe(Session("w1:p1", "working", 5));

        ObserveAfter(_fastTick, Session("w1:p1", "blocked", 6)).Should().ContainSingle().Which.Kind.Should().Be(HerdrActivityKind.WaitingInput);
    }

    [Fact]
    public void Observe_NewPaneAfterTheBaseline_ReportsNothingUntilItChanges() {
        Observe(Session("w1:p1", "idle", 5));

        Observe(Session("w1:p1", "idle", 5), Session("w1:p9", "done", 2)).Should().BeEmpty();
        Observe(Session("w1:p1", "idle", 5), Session("w1:p9", "working", 3)).Should().BeEmpty();
        Observe(Session("w1:p1", "idle", 5), Session("w1:p9", "done", 4)).Should().BeEmpty();
        Observe(Session("w1:p1", "idle", 5), Session("w1:p9", "done", 4)).Should().ContainSingle().Which.Session.Agent.PaneId.Should().Be("w1:p9");
    }
}
