using System.Collections.Concurrent;
using AwesomeAssertions;
using IAConector.Infra.Telegram;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Infra;

public class TelegramCallbackDispatcherTests {

    private static readonly TimeSpan _wait = TimeSpan.FromSeconds(5);

    private readonly Mock<ITelegramBotApi> _botApi = new();
    private readonly ConcurrentQueue<(string Id, string? Text)> _answers = new();

    public TelegramCallbackDispatcherTests() {
        _botApi.Setup(x => x.AnswerCallbackQueryAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .Callback((string id, string? text, CancellationToken _) => _answers.Enqueue((id, text)))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Dispatch_returns_at_once_while_the_button_is_still_being_handled() {
        var release = new TaskCompletionSource();
        var dispatcher = Dispatcher((_, _, _) => release.Task);
        using var cts = new CancellationTokenSource();
        var workers = dispatcher.RunAsync(cts.Token);

        var dispatch = dispatcher.DispatchAsync(Callback("cb1"), CancellationToken.None);

        dispatch.IsCompleted.Should().BeTrue();
        release.SetResult();
        await StopAsync(cts, workers);
    }

    [Fact]
    public async Task Fast_handler_answers_with_its_own_text_only_once() {
        var handled = new TaskCompletionSource();
        var dispatcher = Dispatcher(async (_, answer, ct) => {
            await answer.AnswerAsync("Permitido.", ct);
            await answer.AnswerAsync("otra vez", ct);
            handled.SetResult();
        });
        using var cts = new CancellationTokenSource();
        var workers = dispatcher.RunAsync(cts.Token);

        await dispatcher.DispatchAsync(Callback("cb1"), CancellationToken.None);
        await handled.Task.WaitAsync(_wait);
        await StopAsync(cts, workers);

        _answers.Should().Equal(("cb1", "Permitido."));
    }

    [Fact]
    public async Task Slow_handler_gets_a_processing_ack_before_the_deadline_telegram_imposes() {
        var release = new TaskCompletionSource();
        var handled = new TaskCompletionSource();
        var dispatcher = Dispatcher(async (_, answer, ct) => {
            await release.Task;
            await answer.AnswerAsync("Listo.", ct);
            handled.SetResult();
        }, ackDeadline: TimeSpan.FromMilliseconds(20));
        using var cts = new CancellationTokenSource();
        var workers = dispatcher.RunAsync(cts.Token);

        await dispatcher.DispatchAsync(Callback("cb1"), CancellationToken.None);
        await WaitUntilAsync(() => !_answers.IsEmpty);
        release.SetResult();
        await handled.Task.WaitAsync(_wait);
        await StopAsync(cts, workers);

        _answers.Should().Equal(("cb1", TelegramCallbackDispatcher.SlowAck));
    }

    [Fact]
    public async Task Button_waiting_behind_busy_workers_is_acknowledged_before_any_worker_takes_it() {
        var release = new TaskCompletionSource();
        var started = new ConcurrentQueue<string>();
        var dispatcher = Dispatcher(async (callback, _, _) => {
            started.Enqueue(callback.Id);
            await release.Task;
        }, maxConcurrency: 1, ackDeadline: TimeSpan.FromMilliseconds(20));
        using var cts = new CancellationTokenSource();
        var workers = dispatcher.RunAsync(cts.Token);

        await dispatcher.DispatchAsync(Callback("busy"), CancellationToken.None);
        await dispatcher.DispatchAsync(Callback("waiting"), CancellationToken.None);
        await WaitUntilAsync(() => _answers.Any(a => a.Id == "waiting"));

        started.Should().Equal("busy");
        _answers.Should().Contain(("waiting", TelegramCallbackDispatcher.SlowAck));
        release.SetResult();
        await WaitUntilAsync(() => started.Count == 2);
        await StopAsync(cts, workers);
    }

    [Fact]
    public async Task Dispatch_after_shutdown_started_throws_instead_of_queueing_a_button_nobody_will_run() {
        var dispatcher = Dispatcher((_, _, _) => Task.CompletedTask);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = () => dispatcher.DispatchAsync(Callback("late"), cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _answers.Should().BeEmpty();
    }

    [Fact]
    public async Task Failing_handler_is_answered_and_the_next_button_still_runs() {
        var second = new TaskCompletionSource();
        var dispatcher = Dispatcher((callback, _, _) => {
            if(callback.Id == "cb1") {
                throw new HttpRequestException("herdr caído");
            }

            second.SetResult();
            return Task.CompletedTask;
        }, maxConcurrency: 1);
        using var cts = new CancellationTokenSource();
        var workers = dispatcher.RunAsync(cts.Token);

        await dispatcher.DispatchAsync(Callback("cb1"), CancellationToken.None);
        await dispatcher.DispatchAsync(Callback("cb2"), CancellationToken.None);
        await second.Task.WaitAsync(_wait);
        await WaitUntilAsync(() => _answers.Count == 2);
        await StopAsync(cts, workers);

        _answers.Should().Contain(("cb1", TelegramCallbackDispatcher.FailureAck));
        _answers.Should().Contain(("cb2", null));
    }

    [Fact]
    public async Task Full_queue_rejects_the_button_right_away() {
        var release = new TaskCompletionSource();
        var started = new TaskCompletionSource();
        var dispatcher = Dispatcher(async (_, _, _) => {
            started.TrySetResult();
            await release.Task;
        }, maxConcurrency: 1, capacity: 1);
        using var cts = new CancellationTokenSource();
        var workers = dispatcher.RunAsync(cts.Token);

        await dispatcher.DispatchAsync(Callback("running"), CancellationToken.None);
        await started.Task.WaitAsync(_wait);
        await dispatcher.DispatchAsync(Callback("queued"), CancellationToken.None);
        await dispatcher.DispatchAsync(Callback("rejected"), CancellationToken.None);

        _answers.Should().Equal(("rejected", TelegramCallbackDispatcher.BusyAck));
        release.SetResult();
        await StopAsync(cts, workers);
    }

    [Fact]
    public async Task Buttons_run_in_parallel_up_to_the_limit() {
        var release = new TaskCompletionSource();
        var running = 0;
        var dispatcher = Dispatcher(async (_, _, _) => {
            Interlocked.Increment(ref running);
            await release.Task;
        }, maxConcurrency: 2);
        using var cts = new CancellationTokenSource();
        var workers = dispatcher.RunAsync(cts.Token);

        for(var i = 0; i < 3; i++) {
            await dispatcher.DispatchAsync(Callback($"cb{i}"), CancellationToken.None);
        }

        await WaitUntilAsync(() => Volatile.Read(ref running) == 2);
        await Task.Delay(50);
        Volatile.Read(ref running).Should().Be(2);
        release.SetResult();
        await WaitUntilAsync(() => Volatile.Read(ref running) == 3);
        await StopAsync(cts, workers);
    }

    private TelegramCallbackDispatcher Dispatcher(TelegramCallbackHandler handler, int maxConcurrency = 4, int capacity = 64, TimeSpan? ackDeadline = null) {
        return new TelegramCallbackDispatcher(_botApi.Object, handler, TimeProvider.System, NullLogger.Instance, maxConcurrency, capacity) {
            AckDeadline = ackDeadline ?? TimeSpan.FromSeconds(30)
        };
    }

    private static async Task StopAsync(CancellationTokenSource cts, Task workers) {
        cts.Cancel();
        await workers.WaitAsync(_wait);
    }

    private static async Task WaitUntilAsync(Func<bool> condition) {
        var until = DateTime.UtcNow + _wait;
        while(!condition()) {
            if(DateTime.UtcNow > until) {
                throw new TimeoutException("La condición no se cumplió a tiempo.");
            }

            await Task.Delay(5);
        }
    }

    private static TelegramCallbackQuery Callback(string id) {
        return new TelegramCallbackQuery { Id = id, ChatId = "1001", MessageId = 5, FromId = "1001", Data = "approval:approve:x" };
    }
}
