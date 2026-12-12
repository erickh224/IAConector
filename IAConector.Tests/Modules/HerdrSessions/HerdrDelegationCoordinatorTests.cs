using AwesomeAssertions;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

public partial class HerdrDelegationCoordinatorTests {

    private const string _root = @"C:\Users\dev\source";
    private const string _owner = "1001";

    private static readonly HerdrRequester _requester = new(ChatChannel.Telegram, "chat-1", _owner);

    private readonly Mock<IHerdrClient> _herdrClientMock = new();
    private readonly Mock<IChatOutboundClient> _outboundMock = new();
    private readonly Mock<IChatButtonPrompt> _buttonsMock = new();
    private readonly Mock<ISessionMediaSender> _mediaSenderMock = new();
    private readonly ManualTimeProvider _time = new();
    private readonly InMemoryHerdrDelegationStore _store = new();
    private readonly TopicScreenSettings _screenSettings = new();
    private readonly HerdrSessionsOptions _options = new() {
        Enabled = true,
        AllowedRootPath = _root,
        WritableMode = HerdrWritableMode.Names,
        WritableSessionNames = ["prueba"],
        DelegationStartGraceSeconds = 20,
        DelegationTimeoutMinutes = 120,
        PermissionModeStepMilliseconds = 0,
        AskStepMilliseconds = 0,
        DelegationReplyHint = ""
    };

    private readonly List<string> _sentTexts = [];
    private string? _transcriptFile;
    private readonly List<(string Text, IReadOnlyList<ChatButton> Buttons)> _sentButtons = [];
    private readonly List<IChatOutboundClient> _otherOutbound = [];
    private readonly List<IChatReactions> _reactions = [];
    private HerdrAgent _pruebaAgent = new("w1:p2", "w1", "w1:t2", "claude", "idle", "Claude Code", _root, false, "prueba", 10);
    private readonly HerdrAgent _workAgent = new("w1:p1", "w1", "w1:t1", "claude", "idle", "Trabajo real", _root, false, "", 5);

    public HerdrDelegationCoordinatorTests() {
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_workAgent, _pruebaAgent]);
        _herdrClientMock.Setup(x => x.ListTabsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            new HerdrTab("w1:t1", "w1", "Soportes"),
            new HerdrTab("w1:t2", "w1", "prueba")
        ]);
        _outboundMock.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => _sentTexts.Add(m.Text))
            .Returns(Task.CompletedTask);
        _buttonsMock.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _buttonsMock.Setup(x => x.SendWithButtonsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ChatButton>>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, IReadOnlyList<ChatButton>, CancellationToken>((_, text, buttons, _) => _sentButtons.Add((text, buttons)))
            .Returns(Task.CompletedTask);
    }

    private HerdrTranscriptMarks Marks { get; set; } = null!;

    private HerdrReplyFilesQueue ReplyFiles { get; set; } = null!;

    private IHerdrDelegationCoordinator CreateSut(ILogger<HerdrDelegationCoordinator>? logger = null) {
        var registry = new HerdrCreatedSessionRegistry();
        var services = new ServiceCollection();
        services.AddSingleton(_herdrClientMock.Object);
        services.AddSingleton(registry);
        services.AddSingleton(new HerdrControllerIdentity());
        services.AddSingleton(Microsoft.Extensions.Options.Options.Create(_options));
        services.AddScoped<IHerdrSessionManager, HerdrSessionManager>();
        services.AddSingleton<IHerdrDelegationStore>(_store);
        services.AddSingleton<IHerdrTranscriptMarkStore>(_markStore);
        services.AddSingleton(_accessMock.Object);
        services.AddSingleton(_mediaSenderMock.Object);
        var provider = services.BuildServiceProvider();
        var scopes = provider.GetRequiredService<IServiceScopeFactory>();
        Marks = new HerdrTranscriptMarks(scopes, _time, NullLogger<HerdrTranscriptMarks>.Instance);
        ReplyFiles = new HerdrReplyFilesQueue(scopes, NullLogger<HerdrReplyFilesQueue>.Instance);

        return new HerdrDelegationCoordinator(
            scopes,
            _herdrClientMock.Object,
            registry,
            new FixedTranscriptLocator(() => _transcriptFile),
            Marks,
            _screenSettings,
            ReplyFiles,
            [_outboundMock.Object, .. _otherOutbound],
            [_buttonsMock.Object],
            _reactions,
            new StaticOptionsMonitor(_options),
            _time,
            logger ?? NullLogger<HerdrDelegationCoordinator>.Instance);
    }

    private void SetPrueba(string status, long seq) {
        _pruebaAgent = _pruebaAgent with { Status = status, StateSeq = seq };
    }

    [Fact]
    public async Task DelegateDirectAsync_SendsTheTextAsIsWithoutTheReplyHint() {
        _options.DelegationReplyHint = "Responde breve.";

        var ticket = await CreateSut().DelegateDirectAsync("w1:p2", "¿en qué vas?", _requester);

        ticket.Queued.Should().BeFalse();
        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "¿en qué vas?", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DelegateDirectAsync_FindsTheSessionByItsTerminal() {
        _pruebaAgent = _pruebaAgent with { TerminalId = "term_p" };

        await CreateSut().DelegateDirectAsync("term_p", "hola", _requester);

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "hola", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DelegateDirectAsync_AcceptsAFullTelegramMessageAndRejectsHugeOnes() {
        var sut = CreateSut();
        var fullMessage = new string('a', 4096);

        await sut.DelegateDirectAsync("2", fullMessage, _requester);
        var huge = () => sut.DelegateDirectAsync("2", new string('b', 16001), _requester);

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", fullMessage, It.IsAny<CancellationToken>()), Times.Once);
        await huge.Should().ThrowAsync<InvalidOperationException>().WithMessage("*demasiado larga*");
    }

    [Fact]
    public async Task Queued_instruction_never_goes_to_another_session_that_reuses_the_pane() {
        _pruebaAgent = _pruebaAgent with { TerminalId = "term_p", Status = "working" };
        var sut = CreateSut();
        await sut.DelegateDirectAsync("term_p", "segunda", _requester);

        _pruebaAgent = _pruebaAgent with { TerminalId = "term_nueva", Status = "idle", StateSeq = 50 };
        await sut.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _sentTexts.Should().ContainSingle().Which.Should().Contain("ya no está abierta");
        sut.ListActive().Should().BeEmpty();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_queued_topic_message_turns_its_reaction_to_seen_when_sent_and_only_without_it_gets_a_message(bool reacts, bool expectsText) {
        var reactions = new Mock<IChatReactions>();
        reactions.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        reactions.Setup(x => x.ReactAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(reacts);
        _reactions.Add(reactions.Object);
        SetPrueba("working", 10);
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "y los tests?", _requester with { MessageId = "55" });

        SetPrueba("idle", 11);
        await sut.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "y los tests?", It.IsAny<CancellationToken>()), Times.Once);
        reactions.Verify(x => x.ReactAsync("chat-1", "55", ChatReactionEmojis.Seen, It.IsAny<CancellationToken>()), Times.Once);
        _sentTexts.Any(t => t.Contains("quedó libre")).Should().Be(expectsText);
    }

    [Fact]
    public async Task Queued_instruction_follows_its_terminal_to_its_new_pane() {
        _pruebaAgent = _pruebaAgent with { TerminalId = "term_p", Status = "working" };
        var sut = CreateSut();
        await sut.DelegateDirectAsync("term_p", "segunda", _requester);

        _pruebaAgent = _pruebaAgent with { PaneId = "w1:p7", Status = "idle", StateSeq = 11 };
        await sut.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p7", "segunda", It.IsAny<CancellationToken>()), Times.Once);
        var active = sut.ListActive().Should().ContainSingle().Subject;
        active.PaneId.Should().Be("w1:p7");
        active.TerminalId.Should().Be("term_p");
    }

    [Fact]
    public async Task Direct_reply_comes_from_the_transcript_with_its_footer_and_no_header() {
        _transcriptFile = NewTranscript("""{"type":"user","message":{"content":"turno viejo"}}""");
        var sut = CreateSut();
        await sut.DelegateDirectAsync("w1:p2", "crea hola.txt", _requester);
        AppendTranscript(
            """{"type":"user","timestamp":"2026-12-10T10:00:00Z","message":{"content":"crea hola.txt"}}""",
            """{"type":"assistant","timestamp":"2026-12-10T10:00:02Z","message":{"content":[{"type":"tool_use","id":"t1","name":"Write","input":{"file_path":"C:/src/hola.txt"}}]}}""",
            """{"type":"user","timestamp":"2026-12-10T10:00:03Z","message":{"content":[{"type":"tool_result","tool_use_id":"t1"}]}}""",
            """{"type":"assistant","timestamp":"2026-12-10T10:00:09Z","message":{"content":[{"type":"text","text":"Listo, creé hola.txt."}]}}""");

        SetPrueba("working", 11);
        await sut.TickAsync();
        await FinishTurnAsync(sut);

        _sentTexts.Should().ContainSingle().Which.Should().Be("Listo, creé hola.txt.\n\n⏱ 9 s · 1 paso · ✏️ hola.txt");
        _herdrClientMock.Verify(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_reply_from_the_transcript_carries_its_turn_buttons() {
        var messages = new List<OutboundChatMessage>();
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => messages.Add(m))
            .Returns(Task.CompletedTask);
        _transcriptFile = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():D}.jsonl");
        File.WriteAllText(_transcriptFile, string.Empty);
        var sut = CreateSut();
        await sut.DelegateDirectAsync("w1:p2", "arma la tabla", _requester);
        AppendTranscript(
            """{"type":"user","message":{"content":"arma la tabla"}}""",
            """{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t1","name":"Read","input":{"file_path":"C:/src/datos.csv"}}]}}""",
            """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"t1"}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"| a | b |\n|---|---|\n| 1 | 2 |"}]}}""");

        SetPrueba("working", 11);
        await sut.TickAsync();
        await FinishTurnAsync(sut);

        messages.Should().ContainSingle().Which.Buttons.Select(b => b.Text).Should().Equal("🔍 Pasos", "📄 PDF");
        File.Delete(_transcriptFile);
    }

    [Fact]
    public async Task Approved_delegation_keeps_its_header_and_adds_the_transcript_footer() {
        _transcriptFile = NewTranscript();
        var sut = CreateSut();
        await sut.DelegateAsync("2", "revisa", _requester);
        AppendTranscript(
            """{"type":"user","message":{"content":"revisa"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Todo en orden."}]}}""");

        SetPrueba("working", 11);
        await sut.TickAsync();
        await FinishTurnAsync(sut);

        var text = _sentTexts.Should().ContainSingle().Subject;
        text.Should().StartWith("✅ prueba (#2) terminó");
        text.Should().Contain("📝 revisa").And.EndWith("Todo en orden.");
    }

    private async Task FinishTurnAsync(IHerdrDelegationCoordinator sut, long seq = 12) {
        SetPrueba("idle", seq);
        await sut.TickAsync();
        _time.Advance(HerdrAgentStatus.SettleTime);
        await sut.TickAsync();
    }

    private async Task<IHerdrDelegationCoordinator> WorkingDirectDelegationAsync(string answer) {
        _transcriptFile = NewTranscript();
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "explica", _requester);
        AppendTranscript(
            """{"type":"user","message":{"content":"explica"}}""",
            $$$"""{"type":"assistant","message":{"content":[{"type":"text","text":"{{{answer}}}"}]}}""");
        SetPrueba("working", 11);
        await sut.TickAsync();
        return sut;
    }

    private void FailNextTexts(int count) {
        var failures = count;
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns<OutboundChatMessage, CancellationToken>((m, _) => {
                if(failures-- > 0) {
                    return Task.FromException(new HttpRequestException("Too Many Requests"));
                }

                _sentTexts.Add(m.Text);
                return Task.CompletedTask;
            });
    }

    [Fact]
    public async Task A_brief_idle_between_tools_does_not_finish_the_turn() {
        var sut = await WorkingDirectDelegationAsync("Listo.");

        SetPrueba("idle", 12);
        await sut.TickAsync();
        _time.Advance(TimeSpan.FromSeconds(3));
        SetPrueba("working", 13);
        await sut.TickAsync();
        _time.Advance(TimeSpan.FromSeconds(3));
        SetPrueba("idle", 14);
        await sut.TickAsync();
        _time.Advance(TimeSpan.FromSeconds(6));
        await sut.TickAsync();

        _sentTexts.Should().BeEmpty();

        _time.Advance(TimeSpan.FromSeconds(2));
        await sut.TickAsync();

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Listo.");
    }

    [Fact]
    public async Task Turn_with_a_tool_still_open_in_the_transcript_is_not_finished() {
        _transcriptFile = NewTranscript();
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "corre los tests", _requester);
        AppendTranscript(
            """{"type":"user","message":{"content":"corre los tests"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Voy a correrlos."},{"type":"tool_use","id":"t1","name":"Bash","input":{}}]}}""");
        SetPrueba("working", 11);
        await sut.TickAsync();

        await FinishTurnAsync(sut);
        _sentTexts.Should().BeEmpty();

        AppendTranscript(
            """{"type":"user","message":{"content":[{"type":"tool_result","tool_use_id":"t1"}]}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Pasaron todos."}]}}""");
        await sut.TickAsync();

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Pasaron todos.");
    }

    [Fact]
    public async Task Transcript_without_the_answer_yet_is_read_again_before_falling_back_to_the_screen() {
        _transcriptFile = NewTranscript();
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "explica", _requester);
        AppendTranscript("""{"type":"user","message":{"content":"explica"}}""");
        SetPrueba("working", 11);
        await sut.TickAsync();

        await FinishTurnAsync(sut);
        await sut.TickAsync();
        _sentTexts.Should().BeEmpty();

        AppendTranscript("""{"type":"assistant","message":{"content":[{"type":"text","text":"Aquí va."}]}}""");
        await sut.TickAsync();

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Aquí va.");
        _herdrClientMock.Verify(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(40, 40)]
    [InlineData(null, 200)]
    public async Task The_screen_fallback_reads_the_lines_set_with_monitor_in_the_conversation_that_asked(int? monitorLines, int expected) {
        if(monitorLines is { } lines) {
            _screenSettings.Set(_requester.ConversationId, lines);
        }

        _transcriptFile = NewTranscript();
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ReturnsAsync("❯ explica\n● Respuesta en pantalla.");
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "explica", _requester);
        SetPrueba("working", 11);
        await sut.TickAsync();

        await FinishTurnAsync(sut);
        for(var i = 0; i < 3; i++) {
            await sut.TickAsync();
        }

        _sentTexts.Should().ContainSingle().Which.Should().Contain("Respuesta en pantalla.");
        _herdrClientMock.Verify(x => x.ReadAsync("w1:p2", expected, HerdrReadSource.History, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Transcript_that_never_gets_the_answer_falls_back_to_the_screen_after_three_rereads() {
        _transcriptFile = NewTranscript();
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ReturnsAsync("❯ explica\n● Respuesta en pantalla.");
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "explica", _requester);
        SetPrueba("working", 11);
        await sut.TickAsync();

        await FinishTurnAsync(sut);
        await sut.TickAsync();
        await sut.TickAsync();
        _sentTexts.Should().BeEmpty();
        await sut.TickAsync();

        _sentTexts.Should().ContainSingle().Which.Should().Contain("Respuesta en pantalla.");
    }

    [Fact]
    public async Task Long_transcript_reply_is_sent_whole_for_the_client_to_split() {
        var answer = string.Concat(Enumerable.Repeat("línea de la respuesta larga. ", 400));
        var sut = await WorkingDirectDelegationAsync(answer);

        await FinishTurnAsync(sut);

        _sentTexts.Should().ContainSingle().Which.Should().StartWith(answer.Trim()).And.NotContain("truncada");
    }

    [Fact]
    public async Task Huge_transcript_reply_is_cut_with_a_note_pointing_to_leer() {
        var answer = new string('x', 60_000);
        var sut = await WorkingDirectDelegationAsync(answer);

        await FinishTurnAsync(sut);

        var text = _sentTexts.Should().ContainSingle().Subject;
        text.Length.Should().BeLessThan(46_000);
        text.Should().Contain("(respuesta truncada: usa /leer)");
    }

    [Fact]
    public async Task Long_transcript_reply_to_a_channel_that_does_not_split_is_cut_to_the_reply_limit() {
        var whatsAppTexts = new List<string>();
        var whatsApp = new Mock<IChatOutboundClient>();
        whatsApp.SetupGet(x => x.Channel).Returns(ChatChannel.WhatsApp);
        whatsApp.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => whatsAppTexts.Add(m.Text))
            .Returns(Task.CompletedTask);
        _otherOutbound.Add(whatsApp.Object);
        _transcriptFile = NewTranscript();
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "explica", new HerdrRequester(ChatChannel.WhatsApp, "56911111111", _owner));
        AppendTranscript(
            """{"type":"user","message":{"content":"explica"}}""",
            $$$"""{"type":"assistant","message":{"content":[{"type":"text","text":"{{{new string('x', 6000)}}}"}]}}""");
        SetPrueba("working", 11);
        await sut.TickAsync();

        await FinishTurnAsync(sut);

        var text = whatsAppTexts.Should().ContainSingle().Subject;
        text.Length.Should().BeLessThan(3200);
        text.Should().Contain("(respuesta truncada: usa /leer)");
    }

    [Fact]
    public async Task Final_reply_that_fails_to_send_is_kept_and_retried_until_delivered() {
        var sut = await WorkingDirectDelegationAsync("Listo.");
        FailNextTexts(2);

        await FinishTurnAsync(sut);

        _sentTexts.Should().BeEmpty();
        sut.ListActive().Should().ContainSingle().Which.State.Should().Be("entregando el aviso final");

        await sut.TickAsync();
        _time.Advance(TimeSpan.FromSeconds(5));
        await sut.TickAsync();
        _sentTexts.Should().BeEmpty();

        _time.Advance(TimeSpan.FromSeconds(10));
        await sut.TickAsync();

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Listo.");
        sut.ListActive().Should().BeEmpty();
        _outboundMock.Verify(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task Final_reply_is_given_up_after_the_last_attempt() {
        var sut = await WorkingDirectDelegationAsync("Listo.");
        FailNextTexts(int.MaxValue);

        await FinishTurnAsync(sut);
        for(var attempt = 0; attempt < 10; attempt++) {
            _time.Advance(TimeSpan.FromMinutes(5));
            await sut.TickAsync();
        }

        sut.ListActive().Should().BeEmpty();
        _outboundMock.Verify(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()), Times.Exactly(8));
    }

    [Fact]
    public async Task Files_referenced_in_the_final_reply_are_sent_after_its_text_and_only_once() {
        var events = new List<string>();
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => events.Add("text"))
            .Returns(Task.CompletedTask);
        _mediaSenderMock.Setup(x => x.SendReferencedFilesAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback(() => events.Add("files"))
            .ReturnsAsync(1);
        var sut = await WorkingDirectDelegationAsync("Quedó así: ![g](docs/g.png)");

        await FinishTurnAsync(sut);
        await sut.TickAsync();
        await ReplyFiles.Sent;

        events.Should().Equal("text", "files");
        _mediaSenderMock.Verify(x => x.SendReferencedFilesAsync("Quedó así: ![g](docs/g.png)", _root, ChatChannel.Telegram, "chat-1", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Failing_to_send_the_referenced_files_does_not_hold_the_delivered_reply() {
        _mediaSenderMock.Setup(x => x.SendReferencedFilesAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new IOException("disco"));
        var sut = await WorkingDirectDelegationAsync("Mira g.png");

        await FinishTurnAsync(sut);
        await ReplyFiles.Sent;

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Mira g.png");
        sut.ListActive().Should().BeEmpty();
    }

    [Fact]
    public async Task Slow_file_upload_holds_neither_the_session_lane_nor_the_next_tick() {
        var upload = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        _mediaSenderMock.Setup(x => x.SendReferencedFilesAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(upload.Task);
        var sut = await WorkingDirectDelegationAsync("Quedó así: ![g](docs/g.png)");

        await FinishTurnAsync(sut).WaitAsync(TimeSpan.FromSeconds(10));
        var next = await sut.DelegateDirectAsync("2", "sigue", _requester).WaitAsync(TimeSpan.FromSeconds(10));
        await sut.TickAsync().WaitAsync(TimeSpan.FromSeconds(10));

        next.Queued.Should().BeFalse();
        _store.Rows.Values.Should().ContainSingle(row => row.Instruction == "explica").Which.EndedAt.Should().NotBeNull();
        upload.SetResult(1);
        await ReplyFiles.Sent;
        _mediaSenderMock.Verify(x => x.SendReferencedFilesAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<ChatChannel>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Final_reply_cut_after_some_parts_is_retried_from_the_first_missing_part() {
        var sut = await WorkingDirectDelegationAsync("Listo.");
        var attempts = new List<int>();
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Returns<OutboundChatMessage, CancellationToken>((m, _) => {
                attempts.Add(m.SkipParts);
                return attempts.Count == 1 ? Task.FromException(new ChatPartialDeliveryException(2, 3, new HttpRequestException("Bad Gateway"))) : Task.CompletedTask;
            });

        await FinishTurnAsync(sut);
        _time.Advance(TimeSpan.FromSeconds(5));
        await sut.TickAsync();

        attempts.Should().Equal(0, 2);
        sut.ListActive().Should().BeEmpty();
    }

    [Fact]
    public async Task Undelivered_reply_does_not_hold_back_the_next_instruction_of_the_session() {
        var sut = await WorkingDirectDelegationAsync("Listo.");
        await sut.DelegateDirectAsync("2", "segunda", _requester);
        FailNextTexts(int.MaxValue);

        await FinishTurnAsync(sut);
        await sut.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "segunda", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Closing_the_tab_still_delivers_a_finished_reply_and_does_not_count_it_as_discarded() {
        var sut = await WorkingDirectDelegationAsync("Listo.");
        FailNextTexts(1);
        await FinishTurnAsync(sut);

        var message = await sut.CloseSessionAsync("2");
        _time.Advance(TimeSpan.FromSeconds(5));
        await sut.TickAsync();

        message.Should().NotContain("Descarté");
        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Listo.");
    }

    [Fact]
    public async Task Button_of_the_next_delegation_is_handled_while_a_finished_reply_retry_is_stuck_in_the_chat() {
        var sut = await WorkingDirectDelegationAsync("Listo.");
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(_proceedScreen);
        await sut.DelegateAsync("2", "borra hola.txt", _requester);
        FailNextTexts(1);
        await FinishTurnAsync(sut);
        await sut.TickAsync();
        SetPrueba("blocked", 13);
        await sut.TickAsync();
        var yes = _sentButtons.Should().ContainSingle().Subject.Buttons[0].CallbackData;
        var stuck = new TaskCompletionSource();
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>())).Returns(stuck.Task);
        _time.Advance(TimeSpan.FromSeconds(5));

        var tick = sut.TickAsync();
        var outcome = await sut.HandleButtonAsync(yes, _owner).WaitAsync(TimeSpan.FromSeconds(5));

        tick.IsCompleted.Should().BeFalse();
        outcome.Ack.Should().Be("Enviado.");

        stuck.SetResult();
        await tick;
    }

    [Fact]
    public async Task Permission_prompt_that_fails_to_send_is_presented_again_on_a_later_tick() {
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(_proceedScreen);
        var failures = 1;
        _buttonsMock.Setup(x => x.SendWithButtonsAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<ChatButton>>(), It.IsAny<CancellationToken>()))
            .Returns<string, string, IReadOnlyList<ChatButton>, CancellationToken>((_, text, buttons, _) => {
                if(failures-- > 0) {
                    return Task.FromException(new HttpRequestException("Bad Gateway"));
                }

                _sentButtons.Add((text, buttons));
                return Task.CompletedTask;
            });
        var sut = CreateSut();
        await sut.DelegateAsync("2", "borra hola.txt", _requester);
        SetPrueba("blocked", 11);

        await sut.TickAsync();

        sut.ListActive().Single().State.Should().Be("trabajando");
        await sut.TickAsync();
        _sentButtons.Should().BeEmpty();

        _time.Advance(TimeSpan.FromSeconds(3));
        await sut.TickAsync();

        _sentButtons.Should().ContainSingle();
        sut.ListActive().Single().State.Should().Be("esperando tu permiso");
        var outcome = await sut.HandleButtonAsync(_sentButtons[0].Buttons[0].CallbackData, _owner);
        outcome.Ack.Should().Be("Enviado.");
    }

    [Fact]
    public async Task Every_state_change_is_written_to_the_store() {
        _transcriptFile = NewTranscript();
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(_proceedScreen);
        var sut = CreateSut();
        var ticket = await sut.DelegateAsync("2", "borra hola.txt", _requester);
        _store.Rows[ticket.Id].State.Should().Be("Sent");

        SetPrueba("blocked", 11);
        await sut.TickAsync();
        var blocked = _store.Rows[ticket.Id];
        blocked.State.Should().Be("Blocked");
        blocked.PromptVersion.Should().Be(1);
        blocked.PermissionChoices.Keys.Should().BeEquivalentTo("1", "2", "esc");

        await sut.HandleButtonAsync(_sentButtons.Single().Buttons[0].CallbackData, _owner);
        _store.Rows[ticket.Id].State.Should().Be("Sent");

        AppendTranscript("""{"type":"assistant","message":{"content":[{"type":"text","text":"Borrado."}]}}""");
        SetPrueba("working", 12);
        await sut.TickAsync();
        await FinishTurnAsync(sut, 13);

        _store.Rows[ticket.Id].EndedAt.Should().Be(_time.GetUtcNow());
    }

    [Fact]
    public async Task A_tick_without_changes_writes_nothing() {
        SetPrueba("working", 10);
        var sut = CreateSut();
        await sut.DelegateAsync("2", "tarea", _requester);
        var saves = _store.Saves;

        await sut.TickAsync();
        await sut.TickAsync();

        _store.Saves.Should().Be(saves);
    }

    [Fact]
    public async Task After_a_restart_an_old_permission_button_still_answers_the_prompt() {
        await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;

        var outcome = await CreateSut().HandleButtonAsync(yes, _owner);

        outcome.Ack.Should().Be("Enviado.");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task After_a_restart_the_delegation_is_followed_until_its_reply_is_delivered() {
        await WorkingDirectDelegationAsync("Listo.");

        var restarted = CreateSut();
        await FinishTurnAsync(restarted);

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Listo.");
        _store.Rows.Values.Should().ContainSingle().Which.EndedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task After_a_restart_a_reply_that_could_not_be_sent_is_delivered() {
        var sut = await WorkingDirectDelegationAsync("Listo.");
        FailNextTexts(int.MaxValue);
        await FinishTurnAsync(sut);
        var pending = _store.Rows.Values.Should().ContainSingle().Subject;
        pending.State.Should().Be("Finished");
        pending.PendingNotice.Should().StartWith("Listo.");

        FailNextTexts(0);
        await CreateSut().TickAsync();

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Listo.");
        _store.Rows.Values.Single().EndedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Final_reply_answers_the_message_that_asked_even_after_a_restart() {
        var replies = new List<string?>();
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => replies.Add(m.ReplyToMessageId))
            .Returns(Task.CompletedTask);
        _transcriptFile = NewTranscript();
        await CreateSut().DelegateDirectAsync("2", "explica", _requester with { MessageId = "77" });
        AppendTranscript(
            """{"type":"user","message":{"content":"explica"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Listo."}]}}""");

        var restarted = CreateSut();
        SetPrueba("working", 11);
        await restarted.TickAsync();
        await FinishTurnAsync(restarted);

        _store.Rows.Values.Single().ReplyToMessageId.Should().Be("77");
        replies.Should().ContainSingle().Which.Should().Be("77");
    }

    [Fact]
    public async Task A_hung_database_does_not_hold_the_button_answer_and_the_change_is_saved_later() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        _store.Hang = new TaskCompletionSource();

        var outcome = await sut.HandleButtonAsync(yes, _owner).WaitAsync(TimeSpan.FromSeconds(10));

        outcome.Ack.Should().Be("Enviado.");
        _store.Rows.Values.Single().State.Should().Be("Blocked");

        _store.Hang.SetResult();
        await sut.TickAsync();

        _store.Rows.Values.Single().State.Should().Be("Sent");
    }

    [Fact]
    public async Task While_the_database_is_down_delegations_keep_working_and_are_saved_when_it_is_back() {
        _store.Fail = true;
        SetPrueba("working", 10);
        var sut = CreateSut();

        var ticket = await sut.DelegateAsync("2", "tarea", _requester);
        await sut.TickAsync();

        ticket.Queued.Should().BeTrue();
        sut.ListActive().Should().ContainSingle();

        _store.Fail = false;
        await sut.TickAsync();

        _store.Rows[ticket.Id].State.Should().Be("Queued");
    }

    private async Task<(IHerdrDelegationCoordinator Sut, string OldYes)> FinishedAfterAnsweringAsync() {
        _transcriptFile = NewTranscript();
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        await sut.HandleButtonAsync(yes, _owner);
        AppendTranscript("""{"type":"assistant","message":{"content":[{"type":"text","text":"Borrado."}]}}""");
        SetPrueba("working", 12);
        await sut.TickAsync();
        await FinishTurnAsync(sut, 13);
        sut.ListActive().Should().BeEmpty();
        return (sut, yes);
    }

    [Fact]
    public async Task Button_of_an_ended_delegation_shows_the_current_dialog_when_the_session_is_waiting_again() {
        var (sut, oldYes) = await FinishedAfterAnsweringAsync();
        SetPrueba("blocked", 14);

        var outcome = await sut.HandleButtonAsync(oldYes, _owner);

        outcome.Ack.Should().Be("Te mandé la pregunta actual.");
        var fresh = _sentButtons.Should().HaveCount(2).And.Subject.Last().Buttons;
        fresh[0].CallbackData.Should().NotBe(oldYes);
        sut.ListActive().Should().ContainSingle().Which.State.Should().Be("esperando tu permiso");

        var answer = await sut.HandleButtonAsync(fresh[0].CallbackData, _owner);

        answer.Ack.Should().Be("Enviado.");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "1"), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task Button_of_an_ended_delegation_just_says_it_ended_when_the_session_is_not_waiting() {
        var (sut, oldYes) = await FinishedAfterAnsweringAsync();

        var outcome = await sut.HandleButtonAsync(oldYes, _owner);

        outcome.Should().Be(new HerdrButtonOutcome("Esta solicitud ya terminó.", "⏱️ Esta solicitud ya terminó o venció."));
        _sentButtons.Should().ContainSingle();
    }

    [Fact]
    public async Task Button_of_an_ended_delegation_is_only_for_who_asked() {
        var (sut, oldYes) = await FinishedAfterAnsweringAsync();
        SetPrueba("blocked", 14);

        var outcome = await sut.HandleButtonAsync(oldYes, "9999");

        outcome.Ack.Should().Contain("Solo quien pidió");
        _sentButtons.Should().ContainSingle();
    }

    [Fact]
    public async Task After_a_restart_a_button_of_an_ended_delegation_shows_the_current_dialog() {
        var (_, oldYes) = await FinishedAfterAnsweringAsync();
        SetPrueba("blocked", 14);

        var outcome = await CreateSut().HandleButtonAsync(oldYes, _owner);

        outcome.Ack.Should().Be("Te mandé la pregunta actual.");
        _sentButtons.Should().HaveCount(2);
    }

    [Fact]
    public async Task After_a_restart_a_reopened_ended_delegation_still_answers_the_message_that_asked() {
        var (_, oldYes) = await FinishedAfterAnsweringAsync();
        var ended = _store.Rows.Values.Single();
        await _store.SaveAsync(ended with { ReplyToMessageId = "77" });
        SetPrueba("blocked", 14);

        await CreateSut().HandleButtonAsync(oldYes, _owner);

        _store.Rows.Values.Should().ContainSingle(r => r.EndedAt == null).Which.ReplyToMessageId.Should().Be("77");
    }

    [Fact]
    public async Task Old_button_while_the_session_waits_again_before_the_next_tick_shows_the_current_dialog() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        await sut.HandleButtonAsync(yes, _owner);
        _time.Advance(TimeSpan.FromSeconds(6));

        var outcome = await sut.HandleButtonAsync(yes, _owner);

        outcome.Ack.Should().Be("Te mandé la pregunta actual.");
        _sentButtons.Should().HaveCount(2);
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Button_pressed_before_the_saved_delegations_load_keeps_its_buttons_and_works_once_they_do() {
        await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        _store.FailLoads = true;
        var restarted = CreateSut();

        var early = await restarted.HandleButtonAsync(yes, _owner);

        early.Should().Be(new HerdrButtonOutcome("Estoy retomando las delegaciones: intenta en unos segundos.", null));
        VerifyNoKeysSent();

        _store.FailLoads = false;
        _time.Advance(TimeSpan.FromSeconds(31));
        await restarted.TickAsync();
        var outcome = await restarted.HandleButtonAsync(yes, _owner);

        outcome.Ack.Should().Be("Enviado.");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Instruction_given_before_the_saved_delegations_load_waits_behind_them() {
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "primera", _requester);
        SetPrueba("working", 11);
        await sut.TickAsync();
        SetPrueba("idle", 12);
        _store.FailLoads = true;
        var restarted = CreateSut();

        var ticket = await restarted.DelegateDirectAsync("2", "segunda", _requester);
        _store.FailLoads = false;
        _time.Advance(TimeSpan.FromSeconds(31));
        await restarted.TickAsync();

        ticket.Queued.Should().BeTrue();
        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), "segunda", It.IsAny<CancellationToken>()), Times.Never);
        restarted.ListActive().Select(d => (d.Instruction, d.State)).Should().Equal(("primera", "trabajando"), ("segunda", "en cola"));
    }

    [Fact]
    public async Task Button_pressed_while_herdr_does_not_answer_keeps_its_buttons_for_a_retry() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("herdr no respondió en 10s."));

        var outcome = await sut.HandleButtonAsync(yes, _owner);

        outcome.ReplacementText.Should().BeNull();
        VerifyNoKeysSent();

        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_workAgent, _pruebaAgent]);
        (await sut.HandleButtonAsync(yes, _owner)).Ack.Should().Be("Enviado.");
    }

    [Fact]
    public async Task Button_whose_key_cannot_be_sent_keeps_its_buttons_and_the_prompt_stays_open() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        _herdrClientMock.Setup(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("herdr no respondió en 10s."));

        var outcome = await sut.HandleButtonAsync(yes, _owner);

        outcome.ReplacementText.Should().BeNull();
        sut.ListActive().Single().State.Should().Be("esperando tu permiso");

        _herdrClientMock.Setup(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        (await sut.HandleButtonAsync(yes, _owner)).Ack.Should().Be("Enviado.");
    }

    [Fact]
    public async Task Old_button_of_an_ended_delegation_while_herdr_does_not_answer_keeps_its_buttons() {
        var (sut, oldYes) = await FinishedAfterAnsweringAsync();
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("herdr no respondió en 10s."));

        var outcome = await sut.HandleButtonAsync(oldYes, _owner);

        outcome.ReplacementText.Should().BeNull();
    }

    [Fact]
    public async Task Delegation_that_ended_before_a_late_load_is_not_followed_again_from_its_old_row() {
        _store.FailLoads = true;
        SetPrueba("working", 10);
        var sut = CreateSut();
        var ticket = await sut.DelegateDirectAsync("2", "uno", _requester);
        _store.Rows[ticket.Id].State.Should().Be("Queued");

        _store.FailSaves = true;
        SetPrueba("idle", 11);
        await sut.TickAsync();
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_workAgent]);
        await sut.TickAsync();

        _store.FailLoads = false;
        _time.Advance(TimeSpan.FromSeconds(31));
        await sut.TickAsync();
        await sut.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "uno", It.IsAny<CancellationToken>()), Times.Once);
        _sentTexts.Count(t => t.Contains("ya no está abierta")).Should().Be(1);
        sut.ListActive().Should().BeEmpty();
    }

    [Fact]
    public async Task A_store_that_cannot_load_is_warned_once_and_its_recovery_is_logged() {
        _store.FailLoads = true;
        var logger = new RecordingLogger<HerdrDelegationCoordinator>();
        var sut = CreateSut(logger);

        for(var tick = 0; tick < 4; tick++) {
            await sut.TickAsync();
            _time.Advance(TimeSpan.FromSeconds(31));
        }

        _store.FailLoads = false;
        await sut.TickAsync();

        logger.Entries.Where(e => e.Level >= LogLevel.Information).Select(e => e.Level).Should().Equal(LogLevel.Warning, LogLevel.Information);
    }

    [Fact]
    public async Task Queued_instruction_is_saved_as_sent_as_soon_as_it_is_typed() {
        SetPrueba("working", 10);
        var sut = CreateSut();
        var ticket = await sut.DelegateDirectAsync("2", "haz commit", _requester);
        string? stateWhenNotified = null;
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((_, _) => stateWhenNotified = _store.Rows[ticket.Id].State)
            .Returns(Task.CompletedTask);

        SetPrueba("idle", 11);
        await sut.TickAsync();
        await CreateSut().TickAsync();

        stateWhenNotified.Should().Be("Sent");
        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "haz commit", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Pending_changes_are_saved_when_the_bot_stops() {
        SetPrueba("working", 10);
        _store.FailSaves = true;
        var sut = CreateSut();
        var ticket = await sut.DelegateDirectAsync("2", "tarea", _requester);
        _store.Rows.Should().BeEmpty();

        _store.FailSaves = false;
        await sut.PersistPendingAsync();

        _store.Rows[ticket.Id].State.Should().Be("Queued");
    }

    [Fact]
    public async Task A_row_the_store_always_rejects_does_not_hold_back_the_others_and_is_dropped_after_five_rejections() {
        _options.WritableSessionNames = ["prueba", "Soportes"];
        var badAttempts = 0;
        _store.Reject = r => r.Instruction == "mala" && ++badAttempts > 0;
        var logger = new RecordingLogger<HerdrDelegationCoordinator>();
        var sut = CreateSut(logger);
        await sut.DelegateDirectAsync("2", "mala", _requester);

        var good = new List<string>();
        for(var i = 0; i < 7; i++) {
            good.Add((await sut.DelegateDirectAsync("1", $"buena {i}", _requester)).Id);
        }

        _store.Rows.Keys.Should().BeEquivalentTo(good);
        badAttempts.Should().Be(7);
        logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Error).Which.Message.Should().Contain("dejo de intentar guardarla");
    }

    [Fact]
    public void Stored_delegation_fits_the_session_name_column_and_drops_nul_characters() {
        var delegation = new HerdrDelegation {
            Id = "abc",
            PaneId = "w1:p2",
            SessionName = new string('n', 200),
            Instruction = "uno\0dos",
            Requester = _requester,
            CreatedAt = _time.GetUtcNow(),
            PendingNotice = "fin\0"
        };

        var stored = delegation.ToStored();

        stored.SessionName.Should().HaveLength(StoredHerdrDelegation.MaxSessionNameChars);
        stored.Instruction.Should().Be("unodos");
        stored.PendingNotice.Should().Be("fin");
    }

    [Fact]
    public async Task Ended_rows_drop_their_reply_and_are_purged_a_day_later_without_a_restart() {
        var sut = await WorkingDirectDelegationAsync("Listo.");
        await FinishTurnAsync(sut);
        var ended = _store.Rows.Values.Should().ContainSingle().Subject;
        ended.EndedAt.Should().NotBeNull();
        ended.PendingNotice.Should().BeNull();

        _time.Advance(TimeSpan.FromHours(25));
        await sut.TickAsync();

        _store.Rows.Should().BeEmpty();
    }

    private static string NewTranscript(params string[] lines) {
        var file = Path.Combine(Path.GetTempPath(), $"iac-coordinator-{Guid.NewGuid():N}.jsonl");
        File.WriteAllText(file, string.Concat(lines.Select(l => l + "\n")));
        return file;
    }

    private void AppendTranscript(params string[] lines) {
        File.AppendAllText(_transcriptFile!, string.Concat(lines.Select(l => l + "\n")));
    }

    private sealed class FixedTranscriptLocator(Func<string?> file) : ClaudeTranscriptLocator(new StaticOptionsMonitor(new HerdrSessionsOptions())) {
        public override string? Find(string agentSessionId) => file();
    }

    [Fact]
    public async Task DelegateAsync_ToReadOnlySession_ThrowsWithoutWriting() {
        var act = () => CreateSut().DelegateAsync("1", "borra todo", _requester);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*solo lectura*");
        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task DescribeDelegationAsync_ToReadOnlySession_Throws() {
        var act = () => CreateSut().DescribeDelegationAsync("w1:p1", "hola");

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*solo lectura*");
    }

    [Fact]
    public async Task DelegateAsync_ToIdleWritableSession_SendsPromptImmediately() {
        var ticket = await CreateSut().DelegateAsync("2", "crea hola.txt", _requester);

        ticket.Queued.Should().BeFalse();
        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "crea hola.txt", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DelegateAsync_WithReplyHint_AppendsItAfterInstruction() {
        _options.DelegationReplyHint = "Responde breve.";

        await CreateSut().DelegateAsync("2", "lista tareas", _requester);

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "lista tareas\n\nResponde breve.", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task TickAsync_AfterAgentWorksAndFinishes_NotifiesSummary() {
        var sut = CreateSut();
        await sut.DelegateAsync("2", "crea hola.txt", _requester);
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>()))
            .ReturnsAsync("❯ crea hola.txt\n● Write(hola.txt)\n● Listo, creé hola.txt.\n✻ Cooked for 4s");

        SetPrueba("working", 11);
        await sut.TickAsync();
        _sentTexts.Should().BeEmpty();

        _time.Advance(TimeSpan.FromSeconds(8));
        SetPrueba("done", 12);
        await sut.TickAsync();
        _sentTexts.Should().BeEmpty();

        _time.Advance(HerdrAgentStatus.SettleTime);
        await sut.TickAsync();

        _sentTexts.Should().ContainSingle();
        _sentTexts[0].Should().Contain("prueba (#2) terminó").And.Contain("Write(hola.txt)").And.Contain("Listo, creé hola.txt.");
        sut.ListActive().Should().BeEmpty();
    }

    [Fact]
    public async Task TickAsync_RightAfterSending_DoesNotFinishOnPreviousDoneState() {
        SetPrueba("done", 10);
        var sut = CreateSut();
        await sut.DelegateAsync("2", "crea hola.txt", _requester);

        _time.Advance(TimeSpan.FromSeconds(3));
        await sut.TickAsync();

        _sentTexts.Should().BeEmpty();
        sut.ListActive().Should().ContainSingle();
    }

    [Fact]
    public async Task DelegateAsync_WhenSessionBusy_QueuesAndSendsWhenItFrees() {
        SetPrueba("working", 10);
        var sut = CreateSut();

        var ticket = await sut.DelegateAsync("2", "segunda tarea", _requester);

        ticket.Queued.Should().BeTrue();
        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);

        SetPrueba("idle", 11);
        await sut.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "segunda tarea", It.IsAny<CancellationToken>()), Times.Once);
        _sentTexts.Should().ContainSingle().Which.Should().Contain("en cola");
    }

    [Fact]
    public async Task TickAsync_WhenAgentBlocked_SendsPermissionButtonsAndButtonSendsKey() {
        var sut = CreateSut();
        await sut.DelegateAsync("2", "borra hola.txt", _requester);
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync("Do you want to proceed?\n❯ 1. Yes\n  2. No");

        SetPrueba("blocked", 11);
        await sut.TickAsync();
        await sut.TickAsync();

        _sentButtons.Should().ContainSingle();
        var (text, buttons) = _sentButtons[0];
        text.Should().Contain("Do you want to proceed?");
        buttons.Select(b => b.Text).Should().Equal("1. Yes", "2. No", "Esc (cancelar)");

        var outcome = await sut.HandleButtonAsync(buttons[0].CallbackData, _owner);

        outcome.ReplacementText.Should().Contain("1. Yes");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleButtonAsync_FromAnotherUser_IsRejected() {
        var sut = CreateSut();
        await sut.DelegateAsync("2", "borra hola.txt", _requester);
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync("¿Seguro?\n❯ 1. Sí\n  2. No");
        SetPrueba("blocked", 11);
        await sut.TickAsync();

        var outcome = await sut.HandleButtonAsync(_sentButtons[0].Buttons[0].CallbackData, "9999");

        outcome.Ack.Should().Contain("Solo quien pidió");
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private const string _proceedScreen = "Do you want to proceed?\n❯ 1. Yes\n  2. No";
    private const string _overwriteScreen = "Overwrite config.json?\n❯ 1. Yes\n  2. Yes, allow all edits\n  3. No";

    private string _screen = string.Empty;

    private async Task<IHerdrDelegationCoordinator> BlockedWithButtonsAsync(string screen) {
        _screen = screen;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _screen);
        var sut = CreateSut();
        await sut.DelegateAsync("2", "borra hola.txt", _requester);
        SetPrueba("blocked", 11);
        await sut.TickAsync();
        return sut;
    }

    [Fact]
    public async Task A_new_dialog_after_an_answer_given_outside_the_buttons_is_sent_even_without_a_working_tick_between() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        _screen = _overwriteScreen;
        SetPrueba("blocked", 13);

        await sut.TickAsync();
        await sut.TickAsync();

        _sentButtons.Should().HaveCount(2);
        _sentButtons[1].Text.Should().Contain("Overwrite config.json?");
    }

    [Fact]
    public async Task A_state_change_that_leaves_the_same_dialog_on_screen_does_not_send_it_again() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        SetPrueba("blocked", 13);

        await sut.TickAsync();
        await sut.TickAsync();

        _sentButtons.Should().ContainSingle();
        _herdrClientMock.Verify(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    private void VerifyNoKeysSent() {
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task HandleButtonAsync_WhenScreenUnchanged_RereadsItAndPressesTheKey() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        _screen = "Do you   want to proceed?\n  1. Yes\n❯ 2. No";

        var outcome = await sut.HandleButtonAsync(yes, _owner);

        yes.Should().MatchRegex(@"^hd:[0-9a-f]{8}\.1:1$");
        outcome.Ack.Should().Be("Enviado.");
        _herdrClientMock.Verify(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()), Times.Exactly(2));
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleButtonAsync_WhenQuestionChanged_DoesNotPressAndSendsTheNewOneWithANewVersion() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var oldYes = _sentButtons.Single().Buttons[0].CallbackData;
        _screen = _overwriteScreen;

        var outcome = await sut.HandleButtonAsync(oldYes, _owner);

        outcome.Should().Be(new HerdrButtonOutcome("La pregunta cambió: te mandé la nueva.", "⏱️ La pregunta cambió: responde la nueva."));
        VerifyNoKeysSent();
        _sentButtons.Should().HaveCount(2);
        var (text, buttons) = _sentButtons[1];
        text.Should().Contain("Overwrite config.json?");
        buttons.Select(b => b.Text).Should().Equal("1. Yes", "2. Yes, allow all edits", "3. No", "Esc (cancelar)");
        buttons[0].CallbackData.Should().MatchRegex(@"^hd:[0-9a-f]{8}\.2:1$");

        var retry = await sut.HandleButtonAsync(oldYes, _owner);

        retry.Ack.Should().Be("Ese botón venció.");
        VerifyNoKeysSent();

        await sut.HandleButtonAsync(buttons[2].CallbackData, _owner);

        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "3"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleButtonAsync_WithButtonFromAnEarlierPrompt_IsRejectedAsExpired() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var firstYes = _sentButtons.Single().Buttons[0].CallbackData;
        SetPrueba("working", 12);
        await sut.TickAsync();
        SetPrueba("blocked", 13);
        await sut.TickAsync();

        var outcome = await sut.HandleButtonAsync(firstYes, _owner);

        outcome.Should().Be(new HerdrButtonOutcome("Ese botón venció.", "⏱️ Ese botón venció: usa los de la pregunta más reciente."));
        VerifyNoKeysSent();
        _sentButtons.Should().HaveCount(2);
    }

    [Fact]
    public async Task HandleButtonAsync_WithLegacyButtonWithoutVersion_IsRejectedAsExpired() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var legacy = _sentButtons.Single().Buttons[0].CallbackData.Replace(".1:", ":", StringComparison.Ordinal);

        var outcome = await sut.HandleButtonAsync(legacy, _owner);

        outcome.Ack.Should().Be("Ese botón venció.");
        VerifyNoKeysSent();
    }

    [Fact]
    public async Task HandleButtonAsync_WhenAgentNoLongerBlocked_DoesNotPress() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        SetPrueba("working", 12);

        var outcome = await sut.HandleButtonAsync(_sentButtons.Single().Buttons[0].CallbackData, _owner);

        outcome.Should().Be(new HerdrButtonOutcome("El agente ya no está esperando esa respuesta.", "⏱️ El agente ya no está esperando esa respuesta."));
        VerifyNoKeysSent();
    }

    [Fact]
    public async Task HandleButtonAsync_TappedTwiceWhileTheFirstPressIsInFlight_PressesOnlyOnce() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        var press = new TaskCompletionSource();
        _herdrClientMock.Setup(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Returns(press.Task);

        var first = sut.HandleButtonAsync(yes, _owner);
        var second = sut.HandleButtonAsync(yes, _owner);

        second.IsCompleted.Should().BeFalse();
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Once);

        press.SetResult();
        var outcomes = await Task.WhenAll(first, second);

        outcomes.Select(o => o.Ack).Should().Equal("Enviado.", "El agente ya no está esperando esa respuesta.");
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleButtonAsync_IsHandledWhileATickIsStuckListingHerdr() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        var stuck = new TaskCompletionSource<IReadOnlyList<HerdrAgent>>();
        var calls = 0;
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>()))
            .Returns(() => ++calls == 1 ? stuck.Task : Task.FromResult<IReadOnlyList<HerdrAgent>>([_workAgent, _pruebaAgent]));

        var tick = sut.TickAsync();
        var outcome = await sut.HandleButtonAsync(yes, _owner).WaitAsync(TimeSpan.FromSeconds(5));

        tick.IsCompleted.Should().BeFalse();
        outcome.Ack.Should().Be("Enviado.");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "1"), It.IsAny<CancellationToken>()), Times.Once);

        stuck.SetResult([_workAgent, _pruebaAgent]);
        await tick;
    }

    [Fact]
    public async Task HandleButtonAsync_IsHandledWhileATickIsStuckSendingAnotherSessionsNotice() {
        _options.WritableSessionNames = ["prueba", "Soportes"];
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        await sut.DelegateAsync("1", "revisa", _requester);
        var stuck = new TaskCompletionSource();
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>())).Returns(stuck.Task);
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_pruebaAgent]);

        var tick = sut.TickAsync();
        var outcome = await sut.HandleButtonAsync(yes, _owner).WaitAsync(TimeSpan.FromSeconds(5));

        tick.IsCompleted.Should().BeFalse();
        outcome.Ack.Should().Be("Enviado.");

        stuck.SetResult();
        await tick;
    }

    [Fact]
    public async Task TickAsync_WhenHerdrIsDown_WarnsOnceAndSaysWhenItIsBack() {
        var logger = new RecordingLogger<HerdrDelegationCoordinator>();
        var sut = CreateSut(logger);
        SetPrueba("working", 10);
        await sut.DelegateAsync("2", "tarea", _requester);
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("herdr no respondió en 10s."));

        await sut.TickAsync();
        await sut.TickAsync();
        await sut.TickAsync();
        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_workAgent, _pruebaAgent]);
        await sut.TickAsync();
        await sut.TickAsync();

        logger.Entries.Where(e => e.Level >= LogLevel.Information).Select(e => e.Level).Should().Equal(LogLevel.Warning, LogLevel.Information);
        logger.Entries.Should().OnlyContain(e => e.Exception == null);
    }

    [Fact]
    public async Task HandleButtonAsync_WhenTheRereadFails_DoesNotPressAndKeepsTheButtons() {
        var sut = await BlockedWithButtonsAsync(_proceedScreen);
        var yes = _sentButtons.Single().Buttons[0].CallbackData;
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("herdr no respondió en 10s."));

        var outcome = await sut.HandleButtonAsync(yes, _owner);

        outcome.Should().Be(new HerdrButtonOutcome("No pude leer la pantalla: intenta de nuevo.", null));
        VerifyNoKeysSent();
        _sentButtons.Should().HaveCount(1);

        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_proceedScreen);
        var retry = await sut.HandleButtonAsync(yes, _owner);

        retry.Ack.Should().Be("Enviado.");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleButtonAsync_WithFallbackButtons_PressesEnterWhenTheScreenIsTheSame() {
        var sut = await BlockedWithButtonsAsync("algo que no es un menú\n  1. opción partida en");
        var enter = _sentButtons.Single().Buttons.Single(b => b.Text.StartsWith("Enter", StringComparison.Ordinal)).CallbackData;
        _screen = "algo que  no es un menú\n\n  1. opción partida en  ";

        var outcome = await sut.HandleButtonAsync(enter, _owner);

        outcome.Ack.Should().Be("Enviado.");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "enter"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HandleButtonAsync_WithFallbackButtons_WhenADialogAppeared_DoesNotPressAndSendsIt() {
        var sut = await BlockedWithButtonsAsync("algo que no es un menú");
        var enter = _sentButtons.Single().Buttons.Single(b => b.Text.StartsWith("Enter", StringComparison.Ordinal)).CallbackData;
        _screen = _proceedScreen;

        var outcome = await sut.HandleButtonAsync(enter, _owner);

        outcome.Ack.Should().Be("La pregunta cambió: te mandé la nueva.");
        VerifyNoKeysSent();
        _sentButtons[1].Buttons.Select(b => b.Text).Should().Equal("1. Yes", "2. No", "Esc (cancelar)");
    }

    [Fact]
    public async Task HandleButtonAsync_WithFallbackButtons_WhenTheScreenChanged_DoesNotPressAndSendsIt() {
        var sut = await BlockedWithButtonsAsync("algo que no es un menú");
        var enter = _sentButtons.Single().Buttons.Single(b => b.Text.StartsWith("Enter", StringComparison.Ordinal)).CallbackData;
        _screen = "otra pantalla distinta";

        var outcome = await sut.HandleButtonAsync(enter, _owner);

        outcome.Ack.Should().Be("La pregunta cambió: te mandé la nueva.");
        VerifyNoKeysSent();
        _sentButtons[1].Text.Should().Contain("otra pantalla distinta");
    }

    [Fact]
    public async Task HandleButtonAsync_AfterTheTickCouldNotReadTheScreen_SendsTheRealScreenInsteadOfPressing() {
        _herdrClientMock.SetupSequence(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("herdr no respondió en 10s."))
            .ReturnsAsync("pantalla real sin menú");
        var sut = CreateSut();
        await sut.DelegateAsync("2", "borra hola.txt", _requester);
        SetPrueba("blocked", 11);
        await sut.TickAsync();
        var enter = _sentButtons.Single().Buttons.Single(b => b.Text.StartsWith("Enter", StringComparison.Ordinal)).CallbackData;

        var outcome = await sut.HandleButtonAsync(enter, _owner);

        outcome.Ack.Should().Be("La pregunta cambió: te mandé la nueva.");
        VerifyNoKeysSent();
        _sentButtons[1].Text.Should().Contain("pantalla real sin menú");
    }

    [Fact]
    public async Task CloseSessionAsync_OnReadOnlySession_ThrowsWithoutClosing() {
        var act = () => CreateSut().CloseSessionAsync("1");

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*solo lectura*");
        _herdrClientMock.Verify(x => x.CloseTabAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CloseSessionAsync_OnWritableSession_ClosesItsTab() {
        var message = await CreateSut().CloseSessionAsync("2");

        message.Should().Contain("w1:t2");
        _herdrClientMock.Verify(x => x.CloseTabAsync("w1:t2", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SetPermissionModeAsync_ToAuto_CyclesUntilFooterShowsAutoMode() {
        _herdrClientMock.SetupSequence(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync("❯ \n? for shortcuts")
            .ReturnsAsync("❯ \n⏵⏵ accept edits on (shift+tab to cycle)")
            .ReturnsAsync("❯ \n⏸ plan mode on (shift+tab to cycle)")
            .ReturnsAsync("❯ \n⏵⏵ auto mode on (shift+tab to cycle)");

        var message = await CreateSut().SetPermissionModeAsync("2", AgentPermissionMode.Auto);

        message.Should().Contain("quedó en modo automático");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.Is<IReadOnlyList<string>>(k => k.Single() == "shift+tab"), It.IsAny<CancellationToken>()), Times.Exactly(3));
    }

    [Fact]
    public async Task SetPermissionModeAsync_WhenAlreadyInMode_SendsNoKeys() {
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync("⏵⏵ auto mode on (shift+tab to cycle)");

        var message = await CreateSut().SetPermissionModeAsync("2", AgentPermissionMode.Auto);

        message.Should().Contain("ya estaba");
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SetPermissionModeAsync_WhenModeNeverAppears_StopsAfterFullCycle() {
        _herdrClientMock.SetupSequence(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()))
            .ReturnsAsync("? for shortcuts")
            .ReturnsAsync("⏵⏵ accept edits on")
            .ReturnsAsync("? for shortcuts");

        var message = await CreateSut().SetPermissionModeAsync("2", AgentPermissionMode.Auto);

        message.Should().Contain("No pude");
        _herdrClientMock.Verify(x => x.SendKeysAsync("w1:p2", It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task SetPermissionModeAsync_OnReadOnlySession_ThrowsWithoutKeys() {
        var act = () => CreateSut().SetPermissionModeAsync("1", AgentPermissionMode.Auto);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*solo lectura*");
        _herdrClientMock.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SetPermissionModeAsync_WhileWaitingForPermission_Throws() {
        SetPrueba("blocked", 11);

        var act = () => CreateSut().SetPermissionModeAsync("2", AgentPermissionMode.Auto);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*esperando un permiso*");
    }

    [Fact]
    public void DescribeCreate_WhenDisabled_Throws() {
        var act = () => CreateSut().DescribeCreate("nueva", null, null);

        act.Should().Throw<InvalidOperationException>().WithMessage("*desactivado*");
    }

    private sealed class RecordingLogger<T> : ILogger<T> {
        public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) {
            lock(Entries) {
                Entries.Add((logLevel, formatter(state, exception), exception));
            }
        }
    }

    private sealed class StaticOptionsMonitor(HerdrSessionsOptions value) : IOptionsMonitor<HerdrSessionsOptions> {
        public HerdrSessionsOptions CurrentValue => value;

        public HerdrSessionsOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<HerdrSessionsOptions, string?> listener) => null;
    }
}
