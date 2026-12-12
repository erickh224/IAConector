using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Herdr;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>Señales de vida en el tema: "escribiendo…" mientras trabaja y un solo mensaje de avance que se edita en turnos largos.</summary>
public partial class HerdrActivityMonitorTests {

    private readonly FakeProgressReporter _progressReporter = new();
    private readonly FakeTypingKeeper _typingKeeper = new();

    private void ScreenSaysDone() {
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), It.IsAny<HerdrReadSource>(), It.IsAny<CancellationToken>())).ReturnsAsync("● Listo.");
    }

    private async Task TicksAsync(IHerdrActivityMonitor sut, int count) {
        for(var i = 0; i < count; i++) {
            await TickAsync(sut);
        }
    }

    [Fact]
    public async Task A_long_turn_gets_one_progress_message_edited_every_minute_and_closed_at_the_end() {
        UseForum();
        ScreenSaysDone();
        var sut = CreateSut();

        await TicksAsync(sut, 9);
        _progressReporter.Calls.Should().BeEmpty();

        await TickAsync(sut);
        await TicksAsync(sut, 5);
        _progressReporter.Calls.Should().ContainSingle().Which.Should().Be($"start {TopicOf("w1:p1")} ⏳ Trabajando · 1 min");

        await TickAsync(sut);
        _agent = _agent with { Status = "idle", StateSeq = 6 };
        await TicksAsync(sut, 2);

        _progressReporter.Calls.Should().Equal(
            $"start {TopicOf("w1:p1")} ⏳ Trabajando · 1 min",
            $"edit {TopicOf("w1:p1")} 1 ⏳ Trabajando · 2 min",
            $"edit {TopicOf("w1:p1")} 1 ✅ Terminó tras 2 min");
    }

    [Fact]
    public async Task The_progress_message_shows_steps_and_the_last_step_from_the_transcript() {
        MirroredSession();
        _agent = _agent with { Status = "working", StateSeq = 6 };
        TypedInTheTerminal("arregla el build", "Listo.");
        var sut = CreateSut();

        await TicksAsync(sut, 10);

        _progressReporter.Calls.Should().ContainSingle().Which.Should().EndWith("⏳ Trabajando · 1 min · 1 paso · último: Edit Program.cs");
    }

    [Fact]
    public async Task A_short_turn_or_a_brief_idle_leaves_no_progress_message() {
        UseForum();
        ScreenSaysDone();
        var sut = CreateSut();
        await TicksAsync(sut, 5);
        _agent = _agent with { Status = "idle", StateSeq = 6 };
        await TicksAsync(sut, 2);

        _progressReporter.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Without_a_spare_turn_the_progress_is_tried_again_on_the_next_tick_instead_of_waiting() {
        UseForum();
        ScreenSaysDone();
        _progressReporter.NoSpareTurn = true;
        var sut = CreateSut();

        await TicksAsync(sut, 12);
        _progressReporter.Calls.Should().NotBeEmpty().And.OnlyContain(c => c == "skip");

        _progressReporter.NoSpareTurn = false;
        await TickAsync(sut);

        _progressReporter.Calls[^1].Should().StartWith($"start {TopicOf("w1:p1")} ⏳ Trabajando");
    }

    [Fact]
    public async Task Progress_can_be_turned_off() {
        UseForum();
        _options.ProgressAfterSeconds = 0;

        await TicksAsync(CreateSut(), 20);

        _progressReporter.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_topic_with_progress_off_gets_no_progress_message() {
        UseForum();
        var sut = CreateSut();
        await TickAsync(sut);
        _screenSettings.SetProgress(TopicOf("w1:p1"), false);

        await TicksAsync(sut, 20);

        _progressReporter.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Turning_progress_off_mid_turn_stops_the_edits_and_still_closes_the_message() {
        UseForum();
        ScreenSaysDone();
        var sut = CreateSut();
        await TicksAsync(sut, 10);
        _progressReporter.Calls.Should().ContainSingle();

        _screenSettings.SetProgress(TopicOf("w1:p1"), false);
        await TicksAsync(sut, 15);
        _agent = _agent with { Status = "idle", StateSeq = 6 };
        await TicksAsync(sut, 2);

        _progressReporter.Calls.Should().Equal(
            $"start {TopicOf("w1:p1")} ⏳ Trabajando · 1 min",
            $"edit {TopicOf("w1:p1")} 1 ✅ Terminó tras 4 min");
    }

    [Fact]
    public async Task While_waiting_for_a_permission_the_progress_message_is_edited_once_and_resumes_with_the_work() {
        UseForum();
        _delegationsMock.Setup(x => x.PresentBlockedAsync(It.IsAny<HerdrSession>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var sut = CreateSut();
        await TicksAsync(sut, 10);

        _agent = _agent with { Status = "blocked", StateSeq = 6 };
        await TicksAsync(sut, 60);
        _agent = _agent with { Status = "working", StateSeq = 7 };
        await TickAsync(sut);

        _progressReporter.Calls.Should().Equal(
            $"start {TopicOf("w1:p1")} ⏳ Trabajando · 1 min",
            $"edit {TopicOf("w1:p1")} 1 ⏸️ Esperando tu respuesta · 1 min",
            $"edit {TopicOf("w1:p1")} 1 ⏳ Trabajando · 11 min");
    }

    [Fact]
    public async Task Typing_is_kept_while_working_and_stops_when_blocked_or_quiet() {
        UseForum();
        _delegationsMock.Setup(x => x.PresentBlockedAsync(It.IsAny<HerdrSession>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var sut = CreateSut();

        await TickAsync(sut);
        _typingKeeper.Active.Should().Equal(TopicOf("w1:p1"));
        await TickAsync(sut);
        _typingKeeper.Started.Should().Be(1);

        _agent = _agent with { Status = "blocked", StateSeq = 6 };
        await TickAsync(sut);
        _typingKeeper.Active.Should().BeEmpty();

        _agent = _agent with { Status = "working", StateSeq = 7 };
        await TickAsync(sut);
        _typingKeeper.Active.Should().Equal(TopicOf("w1:p1"));

        _agent = _agent with { Status = "idle", StateSeq = 8 };
        await TickAsync(sut);
        _typingKeeper.Active.Should().BeEmpty();
    }

    [Fact]
    public async Task Sessions_without_a_topic_get_no_typing_nor_progress() {
        await TicksAsync(CreateSut(), 12);

        _typingKeeper.Started.Should().Be(0);
        _progressReporter.Calls.Should().BeEmpty();
    }

    private sealed class FakeProgressReporter : IChatProgressReporter {
        private int _next;

        public List<string> Calls { get; } = [];

        public ChatChannel Channel => ChatChannel.Telegram;

        public Task<string?> StartAsync(string conversationId, string text, CancellationToken cancellationToken = default) {
            Calls.Add($"start {conversationId} {text}");
            return Task.FromResult<string?>((++_next).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        public Task UpdateAsync(string conversationId, string messageHandle, string text, CancellationToken cancellationToken = default) {
            Calls.Add($"edit {conversationId} {messageHandle} {text}");
            return Task.CompletedTask;
        }

        public bool NoSpareTurn { get; set; }

        public Task<string?> StartUnlessThrottledAsync(string conversationId, string text, CancellationToken cancellationToken = default) {
            if(NoSpareTurn) {
                Calls.Add("skip");
                return Task.FromResult<string?>(null);
            }

            return StartAsync(conversationId, text, cancellationToken);
        }

        public async Task<bool> UpdateUnlessThrottledAsync(string conversationId, string messageHandle, string text, CancellationToken cancellationToken = default) {
            if(NoSpareTurn) {
                Calls.Add("skip");
                return false;
            }

            await UpdateAsync(conversationId, messageHandle, text, cancellationToken);
            return true;
        }
    }

    private sealed class FakeTypingKeeper : IChatTypingKeeper {
        public List<string> Active { get; } = [];

        public int Started { get; private set; }

        public ChatChannel Channel => ChatChannel.Telegram;

        public IDisposable Start(string conversationId) {
            Started++;
            Active.Add(conversationId);
            return new Handle(() => Active.Remove(conversationId));
        }

        private sealed class Handle(Action release) : IDisposable {
            public void Dispose() => release();
        }
    }
}
