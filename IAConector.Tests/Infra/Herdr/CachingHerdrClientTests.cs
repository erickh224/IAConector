using AwesomeAssertions;
using IAConector.Abstractions.Herdr;
using IAConector.Infra.Herdr;
using IAConector.Infra.Herdr.Options;
using IAConector.Tests.Modules.Forum;
using Moq;

namespace IAConector.Tests.Infra.Herdr;

public class CachingHerdrClientTests {

    private readonly Mock<IHerdrClient> _innerMock = new();
    private readonly ManualTimeProvider _time = new();
    private readonly HerdrClientOptions _options = new() { ListCacheMilliseconds = 1500 };
    private int _agentListings;

    public CachingHerdrClientTests() {
        _innerMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => {
                _agentListings++;
                return [Agent($"w1:p{_agentListings}")];
            });
    }

    private CachingHerdrClient CreateSut() {
        return new CachingHerdrClient(_innerMock.Object, new StaticOptions<HerdrClientOptions>(_options), _time);
    }

    private static HerdrAgent Agent(string paneId) {
        return new HerdrAgent(paneId, "w1", "w1:t1", "claude", "idle", "Sesión", @"C:\repos", false);
    }

    [Fact]
    public async Task CallsWithinTheLifetime_ShareOneListing() {
        var sut = CreateSut();

        var first = await sut.ListAgentsAsync();
        _time.Advance(TimeSpan.FromMilliseconds(1400));
        var second = await sut.ListAgentsAsync();

        _agentListings.Should().Be(1);
        second.Should().BeSameAs(first);
    }

    [Fact]
    public async Task AfterTheLifetime_ListsAgain() {
        var sut = CreateSut();

        await sut.ListAgentsAsync();
        _time.Advance(TimeSpan.FromMilliseconds(1500));
        var second = await sut.ListAgentsAsync();

        _agentListings.Should().Be(2);
        second.Single().PaneId.Should().Be("w1:p2");
    }

    [Fact]
    public async Task ConcurrentCalls_JoinTheListingInFlight() {
        var pending = new TaskCompletionSource<IReadOnlyList<HerdrAgent>>();
        var calls = 0;
        _innerMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>()))
            .Returns(() => {
                Interlocked.Increment(ref calls);
                return pending.Task;
            });
        var sut = CreateSut();

        var callers = Enumerable.Range(0, 5).Select(_ => sut.ListAgentsAsync()).ToList();
        pending.SetResult([Agent("w1:p1")]);
        var results = await Task.WhenAll(callers);

        calls.Should().Be(1);
        results.Should().AllSatisfy(result => result.Single().PaneId.Should().Be("w1:p1"));
    }

    [Fact]
    public async Task ACallerThatCancels_DoesNotCancelTheSharedListing() {
        var pending = new TaskCompletionSource<IReadOnlyList<HerdrAgent>>();
        var tokens = new List<CancellationToken>();
        _innerMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>()))
            .Returns<CancellationToken>(token => {
                tokens.Add(token);
                return pending.Task;
            });
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();

        var cancelled = sut.ListAgentsAsync(cts.Token);
        var patient = sut.ListAgentsAsync();
        await cts.CancelAsync();
        pending.SetResult([Agent("w1:p1")]);

        await cancelled.Invoking(task => task).Should().ThrowAsync<OperationCanceledException>();
        (await patient).Single().PaneId.Should().Be("w1:p1");
        tokens.Should().ContainSingle().Which.CanBeCanceled.Should().BeFalse();
    }

    [Fact]
    public async Task AFailedListing_IsNotReused() {
        var attempt = 0;
        _innerMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ++attempt == 1
                ? Task.FromException<IReadOnlyList<HerdrAgent>>(new HerdrException(HerdrErrorKind.NotRunning, "herdr no está corriendo"))
                : Task.FromResult<IReadOnlyList<HerdrAgent>>([Agent("w1:p1")]));
        var sut = CreateSut();

        await sut.Invoking(x => x.ListAgentsAsync()).Should().ThrowAsync<HerdrException>();
        var agents = await sut.ListAgentsAsync();

        attempt.Should().Be(2);
        agents.Should().ContainSingle();
    }

    [Fact]
    public async Task EveryWrite_InvalidatesTheListings() {
        _innerMock.Setup(x => x.CreateTabAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("w1:p9");
        var sut = CreateSut();
        var writes = new Func<Task>[] {
            () => sut.PromptAsync("w1:p1", "hola"),
            () => sut.SendKeysAsync("w1:p1", ["Enter"]),
            () => sut.TypeWithoutSubmittingAsync("w1:p1", "texto"),
            () => sut.CreateTabAsync("w1", @"C:\repos", "Nueva"),
            () => sut.StartAgentAsync("w1:p9", "nueva"),
            () => sut.CloseTabAsync("w1:t1")
        };

        await sut.ListAgentsAsync();
        foreach(var write in writes) {
            await write();
            await sut.ListAgentsAsync();
        }

        _agentListings.Should().Be(1 + writes.Length);
    }

    [Fact]
    public async Task AFailedWrite_AlsoInvalidates() {
        _innerMock.Setup(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HerdrException(HerdrErrorKind.PaneNotFound, "el panel ya no existe"));
        var sut = CreateSut();

        await sut.ListAgentsAsync();
        await sut.Invoking(x => x.PromptAsync("w1:p1", "hola")).Should().ThrowAsync<HerdrException>();
        await sut.ListAgentsAsync();

        _agentListings.Should().Be(2);
    }

    [Fact]
    public async Task TabsAndWorkspaces_AreSharedToo() {
        _innerMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new HerdrTab("w1:t1", "w1", "Prueba")]);
        _innerMock.Setup(x => x.ListWorkspacesAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new HerdrWorkspace("w1", "Generic")]);
        var sut = CreateSut();

        await sut.ListTabsAsync();
        await sut.ListTabsAsync();
        await sut.ListWorkspacesAsync();
        await sut.ListWorkspacesAsync();

        _innerMock.Verify(x => x.ListTabsAsync(It.IsAny<CancellationToken>()), Times.Once);
        _innerMock.Verify(x => x.ListWorkspacesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Reads_AreNeverShared() {
        _innerMock.Setup(x => x.ReadAsync("w1:p1", 10, HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync("pantalla");
        var sut = CreateSut();

        await sut.ReadAsync("w1:p1", 10, HerdrReadSource.Visible);
        await sut.ReadAsync("w1:p1", 10, HerdrReadSource.Visible);

        _innerMock.Verify(x => x.ReadAsync("w1:p1", 10, HerdrReadSource.Visible, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task WithZeroLifetime_EveryCallListsAndKeepsTheCallerToken() {
        _options.ListCacheMilliseconds = 0;
        var sut = CreateSut();
        using var cts = new CancellationTokenSource();

        await sut.ListAgentsAsync(cts.Token);
        await sut.ListAgentsAsync(cts.Token);

        _agentListings.Should().Be(2);
        _innerMock.Verify(x => x.ListAgentsAsync(cts.Token), Times.Exactly(2));
    }
}
