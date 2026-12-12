using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>Espejo del transcript: los turnos escritos en la terminal llegan enteros al tema de su sesión.</summary>
public partial class HerdrActivityMonitorTests {

    private readonly Mock<IChatOutboundClient> _outboundMock = CreateOutboundMock();
    private readonly List<(string ConversationId, string Text)> _texts = [];
    private readonly List<OutboundChatMessage> _messages = [];
    private readonly InMemoryHerdrTranscriptMarkStore _markStore = new();
    private readonly Mock<ISessionMediaSender> _mediaSenderMock = new();
    private string? _transcriptFile;
    private int _failNextTexts;

    private HerdrTranscriptMarks Marks { get; set; } = null!;

    private HerdrReplyFilesQueue ReplyFiles { get; set; } = null!;

    private static Mock<IChatOutboundClient> CreateOutboundMock() {
        var mock = new Mock<IChatOutboundClient>();
        mock.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        return mock;
    }

    private void CaptureTexts() {
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns<OutboundChatMessage, CancellationToken>((m, _) => {
                if(_failNextTexts > 0) {
                    _failNextTexts--;
                    return Task.FromException(new HttpRequestException("Too Many Requests"));
                }

                _texts.Add((m.ConversationId, m.Text));
                _messages.Add(m);
                return Task.CompletedTask;
            });
    }

    private void MirroredSession() {
        UseForum();
        CaptureTexts();
        _agent = _agent with { Status = "idle", StateSeq = 5, TerminalId = "term_1", AgentSessionId = "s1" };
        _transcriptFile = Path.Combine(Path.GetTempPath(), $"iac-mirror-{Guid.NewGuid():N}.jsonl");
        File.WriteAllText(_transcriptFile, """{"type":"user","message":{"content":"turno de antes"}}""" + "\n" + """{"type":"assistant","message":{"content":[{"type":"text","text":"Respuesta vieja."}]}}""" + "\n");
    }

    private void Append(params string[] lines) {
        File.AppendAllText(_transcriptFile!, string.Concat(lines.Select(l => l + "\n")));
    }

    private void TypedInTheTerminal(string prompt, string answer) {
        Append(
            $$$"""{"type":"user","timestamp":"2026-12-10T10:00:00Z","message":{"content":"{{{prompt}}}"}}""",
            """{"type":"assistant","timestamp":"2026-12-10T10:00:05Z","message":{"content":[{"type":"tool_use","id":"t1","name":"Edit","input":{"file_path":"C:/src/Program.cs"}}]}}""",
            """{"type":"user","timestamp":"2026-12-10T10:00:06Z","message":{"content":[{"type":"tool_result","tool_use_id":"t1"}]}}""",
            $$$"""{"type":"assistant","timestamp":"2026-12-10T10:02:00Z","message":{"content":[{"type":"text","text":"{{{answer}}}"}]}}""");
    }

    private async Task WorkThenSettleAsync(IHerdrActivityMonitor sut, long seq) {
        _agent = _agent with { Status = "working", StateSeq = seq };
        await TickAsync(sut);
        _agent = _agent with { Status = "idle", StateSeq = seq + 1 };
        await TickAsync(sut);
        await TickAsync(sut);
    }

    [Fact]
    public async Task A_turn_typed_in_the_terminal_reaches_the_topic_whole_with_its_prompt_and_footer() {
        MirroredSession();
        var sut = CreateSut();
        await TickAsync(sut);
        var longAnswer = "Listo: " + new string('x', 2000);

        TypedInTheTerminal("arregla el build", longAnswer);
        await WorkThenSettleAsync(sut, 6);

        var (conversation, text) = _texts.Should().ContainSingle().Subject;
        conversation.Should().Be(TopicOf("term_1"));
        text.Should().Be($"> 💬 arregla el build\n\n{longAnswer}\n\n⏱ 2 min · 1 paso · ✏️ Program.cs");
        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_mirrored_turn_with_tools_carries_the_steps_button_for_its_own_bytes() {
        MirroredSession();
        var named = Path.Combine(Path.GetDirectoryName(_transcriptFile)!, $"{Guid.NewGuid():D}.jsonl");
        File.Move(_transcriptFile!, named);
        _transcriptFile = named;
        var sut = CreateSut();
        await TickAsync(sut);
        var start = ClaudeTranscript.Size(_transcriptFile);

        TypedInTheTerminal("arregla el build", "Listo.");
        await WorkThenSettleAsync(sut, 6);

        var button = _messages.Should().ContainSingle().Subject.Buttons.Should().ContainSingle().Subject;
        button.Text.Should().Be("🔍 Pasos");
        var reference = HerdrTurnButtons.Parse(button.CallbackData)!;
        reference.TranscriptId.Should().Be(Guid.Parse(Path.GetFileNameWithoutExtension(named)));
        (reference.From, reference.To).Should().Be((start, ClaudeTranscript.Size(_transcriptFile)));
    }

    [Fact]
    public async Task History_from_before_the_first_sight_is_not_dumped() {
        MirroredSession();
        var sut = CreateSut();

        await TickAsync(sut);
        await TickAsync(sut);
        await TickAsync(sut);

        _texts.Should().BeEmpty();
    }

    [Fact]
    public async Task A_turn_already_running_at_first_sight_is_mirrored_when_it_ends() {
        MirroredSession();
        TypedInTheTerminal("corre los tests", "Pasaron.");
        _agent = _agent with { Status = "working", StateSeq = 6 };
        var sut = CreateSut();
        await TickAsync(sut);

        _agent = _agent with { Status = "idle", StateSeq = 7 };
        await TickAsync(sut);
        await TickAsync(sut);

        _texts.Should().ContainSingle().Which.Text.Should().StartWith("> 💬 corre los tests\n\nPasaron.");
    }

    [Fact]
    public async Task A_turn_with_a_tool_still_open_waits() {
        MirroredSession();
        var sut = CreateSut();
        await TickAsync(sut);
        Append(
            """{"type":"user","message":{"content":"despliega"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Voy."},{"type":"tool_use","id":"t9","name":"Bash","input":{}}]}}""");

        await WorkThenSettleAsync(sut, 6);
        _texts.Should().BeEmpty();

        Append(
            """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"t9"}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Desplegado."}]}}""");
        await TickAsync(sut);

        _texts.Should().ContainSingle().Which.Text.Should().Contain("Desplegado.");
    }

    [Fact]
    public async Task A_restart_neither_resends_nor_loses_turns() {
        MirroredSession();
        var sut = CreateSut();
        await TickAsync(sut);
        TypedInTheTerminal("uno", "Primero.");
        await WorkThenSettleAsync(sut, 6);

        TypedInTheTerminal("dos", "Segundo.");
        var restarted = CreateSut();
        await TickAsync(restarted);
        await TickAsync(restarted);

        _texts.Select(t => t.Text).Should().HaveCount(2).And.SatisfyRespectively(
            first => first.Should().Contain("Primero."),
            second => second.Should().Contain("Segundo."));
    }

    [Fact]
    public async Task A_failed_send_does_not_advance_and_is_retried_once_it_goes_through() {
        MirroredSession();
        var sut = CreateSut();
        await TickAsync(sut);
        _failNextTexts = 1;

        TypedInTheTerminal("uno", "Primero.");
        await WorkThenSettleAsync(sut, 6);
        _texts.Should().BeEmpty();

        await TickAsync(sut);
        await TickAsync(sut);

        _texts.Should().ContainSingle().Which.Text.Should().Contain("Primero.");
    }

    [Fact]
    public async Task A_turn_reported_by_a_delegation_is_not_mirrored_again() {
        MirroredSession();
        var sut = CreateSut();
        await TickAsync(sut);
        TypedInTheTerminal("de la terminal", "Antes.");
        var claimFrom = new FileInfo(_transcriptFile!).Length;
        Marks.Claim("term_1", _transcriptFile, claimFrom);
        _delegationsMock.Setup(x => x.ListActive()).Returns([new HerdrDelegationSnapshot("d1", 1, "Soportes", "w1:p1", "trabajando", "hola", TimeSpan.Zero, "term_1")]);
        TypedInTheTerminal("hola", "Respuesta de la delegación.");
        await WorkThenSettleAsync(sut, 6);
        _texts.Should().BeEmpty();

        Marks.Release("term_1", _transcriptFile, new FileInfo(_transcriptFile!).Length);
        _delegationsMock.Setup(x => x.ListActive()).Returns([]);
        await TickAsync(sut);
        await TickAsync(sut);

        _texts.Should().ContainSingle().Which.Text.Should().Contain("Antes.").And.NotContain("delegación");
    }

    [Fact]
    public async Task A_terminal_turn_is_mirrored_while_a_chat_instruction_waits_in_the_queue_behind_it() {
        MirroredSession();
        var sut = CreateSut();
        await TickAsync(sut);
        _delegationsMock.Setup(x => x.ListActive()).Returns([new HerdrDelegationSnapshot("d1", 1, "Soportes", "w1:p1", "en cola", "¿y los tests?", TimeSpan.Zero, "term_1", Following: false, Queued: true)]);

        TypedInTheTerminal("arregla el build", "Build arreglado.");
        await WorkThenSettleAsync(sut, 6);

        _texts.Should().ContainSingle().Which.Text.Should().Contain("Build arreglado.");
    }

    [Fact]
    public async Task Many_pending_turns_send_only_the_last_three_with_a_note() {
        MirroredSession();
        var sut = CreateSut();
        await TickAsync(sut);
        foreach(var n in Enumerable.Range(1, 5)) {
            TypedInTheTerminal($"p{n}", $"R{n}.");
        }

        await WorkThenSettleAsync(sut, 6);

        _texts.Select(t => t.Text).Should().SatisfyRespectively(
            first => first.Should().StartWith("(omití 2 turnos anteriores)\n\n> 💬 p3"),
            second => second.Should().Contain("R4."),
            third => third.Should().Contain("R5."));
    }

    [Fact]
    public async Task Files_referenced_in_a_mirrored_turn_are_sent_to_its_topic_after_the_text() {
        MirroredSession();
        var events = new List<string>();
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback(() => events.Add("text"))
            .Returns(Task.CompletedTask);
        _mediaSenderMock.Setup(x => x.SendReferencedFilesAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => events.Add("files"))
            .ReturnsAsync(1);
        var sut = CreateSut();
        await TickAsync(sut);

        TypedInTheTerminal("grafica", "Quedó en docs/g.png");
        await WorkThenSettleAsync(sut, 6);
        await ReplyFiles.Sent;

        events.Should().Equal("text", "files");
        _mediaSenderMock.Verify(x => x.SendReferencedFilesAsync("Quedó en docs/g.png", _root, ChatChannel.Telegram, TopicOf("term_1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Files_of_a_read_only_session_are_looked_up_only_under_the_allowed_root() {
        MirroredSession();
        _options.WritableMode = HerdrWritableMode.Names;
        var sut = CreateSut();
        await TickAsync(sut);

        TypedInTheTerminal("grafica", "Quedó en docs/g.png");
        await WorkThenSettleAsync(sut, 6);
        await ReplyFiles.Sent;

        _mediaSenderMock.Verify(x => x.SendReferencedFilesAsync("Quedó en docs/g.png", null, ChatChannel.Telegram, TopicOf("term_1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Files_of_a_turn_that_failed_to_send_wait_for_its_retry() {
        MirroredSession();
        var sut = CreateSut();
        await TickAsync(sut);
        _failNextTexts = 1;

        TypedInTheTerminal("grafica", "Quedó en docs/g.png");
        await WorkThenSettleAsync(sut, 6);
        await ReplyFiles.Sent;
        _mediaSenderMock.Verify(x => x.SendReferencedFilesAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        await TickAsync(sut);
        await TickAsync(sut);
        await ReplyFiles.Sent;

        _mediaSenderMock.Verify(x => x.SendReferencedFilesAsync("Quedó en docs/g.png", _root, ChatChannel.Telegram, TopicOf("term_1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_slow_file_upload_does_not_hold_the_next_tick() {
        MirroredSession();
        var upload = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _mediaSenderMock.Setup(x => x.SendReferencedFilesAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(upload.Task);
        var sut = CreateSut();
        await TickAsync(sut);

        TypedInTheTerminal("uno", "Ver docs/g.png");
        await WorkThenSettleAsync(sut, 6).WaitAsync(TimeSpan.FromSeconds(10));
        TypedInTheTerminal("dos", "Segundo.");
        await WorkThenSettleAsync(sut, 8).WaitAsync(TimeSpan.FromSeconds(10));

        _texts.Select(t => t.Text).Should().HaveCount(2);
        upload.SetResult(1);
        await ReplyFiles.Sent;
    }

    [Fact]
    public async Task With_the_mirror_off_the_finished_notice_still_comes_from_the_screen() {
        MirroredSession();
        _options.MirrorTerminalTurns = false;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p1", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>())).ReturnsAsync("● Listo.");
        var sut = CreateSut();
        await TickAsync(sut);

        TypedInTheTerminal("uno", "Primero.");
        await WorkThenSettleAsync(sut, 6);

        _texts.Should().BeEmpty();
        _sent.Should().ContainSingle().Which.Text.Should().StartWith("✅ Soportes (#1) terminó");
    }

    private sealed class FixedTranscriptLocator(Func<string?> file) : ClaudeTranscriptLocator(new StaticOptionsMonitor<HerdrSessionsOptions>(new HerdrSessionsOptions())) {
        public override string? Find(string agentSessionId) => file();
    }
}
