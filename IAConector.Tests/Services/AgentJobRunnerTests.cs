using System.Collections.Concurrent;
using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Services.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Services;

public class AgentJobRunnerTests {

    private const string _worker = "PC:100:1";

    private readonly FakeQueue _queue = new();
    private readonly Mock<IChatAssistantAppService> _chatAssistant = new();

    [Fact]
    public async Task Successful_job_is_completed_and_never_failed() {
        await Runner().RunAsync(Job(), _worker, TimeSpan.FromMinutes(15), CancellationToken.None);

        _queue.Completed.Should().ContainSingle();
        _queue.Failed.Should().BeEmpty();
    }

    [Fact]
    public async Task Failing_job_goes_back_through_fail_with_its_error() {
        _chatAssistant.Setup(x => x.HandleInboundAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("base caída", new TimeoutException("timeout")));

        await Runner().RunAsync(Job(), _worker, TimeSpan.FromMinutes(15), CancellationToken.None);

        _queue.Failed.Should().ContainSingle().Which.Error.Should().Be("base caída | timeout");
        _queue.Completed.Should().BeEmpty();
    }

    [Fact]
    public async Task Job_that_worked_is_not_requeued_when_marking_it_complete_fails() {
        _queue.CompleteFailures = 10;
        var job = Job();
        var runner = Runner();

        await runner.RunAsync(job, _worker, TimeSpan.FromMinutes(15), CancellationToken.None);

        _queue.Failed.Should().BeEmpty();
        _queue.CompleteCalls.Should().Be(3);
        runner.PendingCompletions.Should().Equal(job.Id);
    }

    [Fact]
    public async Task Completion_that_failed_once_is_retried_right_away() {
        _queue.CompleteFailures = 1;
        var runner = Runner();

        await runner.RunAsync(Job(), _worker, TimeSpan.FromMinutes(15), CancellationToken.None);

        _queue.Completed.Should().ContainSingle();
        runner.PendingCompletions.Should().BeEmpty();
    }

    [Fact]
    public async Task Pending_completion_is_flushed_before_the_reaper_can_requeue_it() {
        _queue.CompleteFailures = 3;
        var job = Job();
        var runner = Runner();
        await runner.RunAsync(job, _worker, TimeSpan.FromMinutes(15), CancellationToken.None);

        var flushed = await runner.FlushPendingAsync(CancellationToken.None);

        flushed.Should().BeTrue();
        _queue.Completed.Should().Equal(job.Id);
        runner.PendingCompletions.Should().BeEmpty();
    }

    [Fact]
    public async Task Flush_reports_when_the_queue_is_still_down() {
        _queue.CompleteFailures = 10;
        var runner = Runner();
        await runner.RunAsync(Job(), _worker, TimeSpan.FromMinutes(15), CancellationToken.None);

        var flushed = await runner.FlushPendingAsync(CancellationToken.None);

        flushed.Should().BeFalse();
    }

    [Fact]
    public async Task Lease_is_renewed_while_a_long_turn_runs_and_stops_afterwards() {
        var release = new TaskCompletionSource();
        _chatAssistant.Setup(x => x.HandleInboundAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns(async () => {
                await release.Task;
                return null;
            });
        var job = Job();

        var run = Runner().RunAsync(job, _worker, TimeSpan.FromMilliseconds(60), CancellationToken.None);
        await WaitUntilAsync(() => _queue.Renewals.Count >= 3);
        release.SetResult();
        await run;
        var renewalsAtEnd = _queue.Renewals.Count;
        await Task.Delay(100);

        _queue.Renewals.Count.Should().Be(renewalsAtEnd);
        _queue.Renewals.Should().OnlyContain(r => r.JobId == job.Id && r.WorkerId == _worker);
    }

    [Fact]
    public async Task Renewal_stops_when_the_lease_was_taken_by_someone_else() {
        _queue.LeaseStillOwned = false;
        var release = new TaskCompletionSource();
        _chatAssistant.Setup(x => x.HandleInboundAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns(async () => {
                await release.Task;
                return null;
            });

        var run = Runner().RunAsync(Job(), _worker, TimeSpan.FromMilliseconds(30), CancellationToken.None);
        await WaitUntilAsync(() => _queue.Renewals.Count >= 1);
        await Task.Delay(100);
        release.SetResult();
        await run;

        _queue.Renewals.Should().ContainSingle();
        _queue.Completed.Should().BeEmpty();
        _queue.Failed.Should().BeEmpty();
    }

    [Fact]
    public async Task Lost_lease_cancels_the_turn_and_leaves_the_job_to_its_new_owner() {
        _queue.LeaseStillOwned = false;
        var turnCancelled = false;
        _chatAssistant.Setup(x => x.HandleInboundAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns(async (InboundChatMessage _, CancellationToken token) => {
                try {
                    await Task.Delay(Timeout.Infinite, token);
                } catch(OperationCanceledException) {
                    turnCancelled = true;
                    throw;
                }

                return null;
            });

        await Runner().RunAsync(Job(), _worker, TimeSpan.FromMilliseconds(30), CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        turnCancelled.Should().BeTrue();
        _queue.Completed.Should().BeEmpty();
        _queue.Failed.Should().BeEmpty();
    }

    [Fact]
    public async Task Failed_renewal_is_retried_soon_instead_of_after_a_whole_interval() {
        _queue.RenewFailures = 1;
        var release = new TaskCompletionSource();
        _chatAssistant.Setup(x => x.HandleInboundAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns(async () => {
                await release.Task;
                return null;
            });

        var run = Runner(renewalRetryDelay: TimeSpan.FromMilliseconds(10)).RunAsync(Job(), _worker, TimeSpan.FromSeconds(3), CancellationToken.None);
        await WaitUntilAsync(() => _queue.RenewalTimes.Count >= 2);
        release.SetResult();
        await run;

        var times = _queue.RenewalTimes.ToArray();
        (times[1] - times[0]).Should().BeLessThan(TimeSpan.FromMilliseconds(500));
        _queue.Completed.Should().ContainSingle();
    }

    [Fact]
    public async Task Turn_that_finished_is_completed_even_if_shutdown_started_right_after() {
        using var cts = new CancellationTokenSource();
        _chatAssistant.Setup(x => x.HandleInboundAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns(() => {
                cts.Cancel();
                return Task.FromResult<OutboundChatMessage?>(null);
            });
        var job = Job();

        await Runner().RunAsync(job, _worker, TimeSpan.FromMinutes(15), cts.Token);

        _queue.Completed.Should().Equal(job.Id);
    }

    [Fact]
    public async Task Job_no_longer_owned_is_not_left_pending_when_completing() {
        _queue.StillOwnedOnSettle = false;
        var runner = Runner();

        await runner.RunAsync(Job(), _worker, TimeSpan.FromMinutes(15), CancellationToken.None);

        _queue.Completed.Should().BeEmpty();
        runner.PendingCompletions.Should().BeEmpty();
    }

    [Fact]
    public async Task Failure_that_could_not_be_recorded_is_retried_by_the_flush() {
        _queue.FailFailures = 1;
        _chatAssistant.Setup(x => x.HandleInboundAsync(It.IsAny<InboundChatMessage>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Claude no responde"));
        var job = Job();
        var runner = Runner();
        await runner.RunAsync(job, _worker, TimeSpan.FromMinutes(15), CancellationToken.None);
        runner.PendingFailures.Should().Equal(job.Id);

        var flushed = await runner.FlushPendingAsync(CancellationToken.None);

        flushed.Should().BeTrue();
        _queue.Failed.Should().ContainSingle().Which.Should().Be((job.Id, "Claude no responde"));
        _queue.SettledBy.Should().OnlyContain(w => w == _worker);
    }

    private AgentJobRunner Runner(TimeSpan? renewalRetryDelay = null) {
        var services = new ServiceCollection();
        services.AddSingleton<IAgentJobQueue>(_queue);
        services.AddSingleton(_chatAssistant.Object);
        return new AgentJobRunner(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), TimeProvider.System, NullLogger.Instance) {
            CompletionRetryDelay = TimeSpan.Zero,
            RenewalRetryDelay = renewalRetryDelay ?? TimeSpan.FromSeconds(10)
        };
    }

    private static ClaimedAgentJob Job() {
        return new ClaimedAgentJob {
            Id = Guid.NewGuid(),
            Attempts = 1,
            MaxAttempts = 3,
            Message = new InboundChatMessage {
                MessageId = "7",
                Channel = ChatChannel.Telegram,
                ConversationId = "1001",
                Sender = new ChatUser { Id = "1001" },
                Text = "hola"
            }
        };
    }

    private static async Task WaitUntilAsync(Func<bool> condition) {
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while(!condition()) {
            if(DateTime.UtcNow > until) {
                throw new TimeoutException("La condición no se cumplió a tiempo.");
            }

            await Task.Delay(5);
        }
    }

    private sealed class FakeQueue : IAgentJobQueue {
        private int _completeCalls;
        private int _failCalls;
        private int _renewCalls;

        public ConcurrentQueue<Guid> Completed { get; } = new();
        public ConcurrentQueue<(Guid JobId, string Error)> Failed { get; } = new();
        public ConcurrentQueue<(Guid JobId, string WorkerId)> Renewals { get; } = new();
        public ConcurrentQueue<DateTime> RenewalTimes { get; } = new();
        public ConcurrentQueue<string> SettledBy { get; } = new();
        public int CompleteFailures { get; set; }
        public int FailFailures { get; set; }
        public int RenewFailures { get; set; }
        public bool LeaseStillOwned { get; set; } = true;
        public bool StillOwnedOnSettle { get; set; } = true;
        public int CompleteCalls => Volatile.Read(ref _completeCalls);

        public Task<bool> CompleteAsync(Guid jobId, string workerId, CancellationToken cancellationToken = default) {
            cancellationToken.ThrowIfCancellationRequested();
            if(Interlocked.Increment(ref _completeCalls) <= CompleteFailures) {
                throw new InvalidOperationException("la base no responde");
            }

            SettledBy.Enqueue(workerId);
            if(StillOwnedOnSettle) {
                Completed.Enqueue(jobId);
            }

            return Task.FromResult(StillOwnedOnSettle);
        }

        public Task<bool> FailAsync(Guid jobId, string workerId, string error, CancellationToken cancellationToken = default) {
            if(Interlocked.Increment(ref _failCalls) <= FailFailures) {
                throw new InvalidOperationException("la base no responde");
            }

            SettledBy.Enqueue(workerId);
            Failed.Enqueue((jobId, error));
            return Task.FromResult(StillOwnedOnSettle);
        }

        public Task<bool> RenewLeaseAsync(Guid jobId, string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default) {
            RenewalTimes.Enqueue(DateTime.UtcNow);
            if(Interlocked.Increment(ref _renewCalls) <= RenewFailures) {
                throw new InvalidOperationException("la base no responde");
            }

            Renewals.Enqueue((jobId, workerId));
            return Task.FromResult(LeaseStillOwned);
        }

        public Task<Guid> EnqueueAsync(InboundChatMessage message, int maxAttempts = 3, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<ClaimedAgentJob?> ClaimNextAsync(string workerId, TimeSpan leaseDuration, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> ReapExpiredLeasesAsync(string exceptLockedByPrefix, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> RecoverOrphansAsync(string machinePrefix, string currentProcessPrefix, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
