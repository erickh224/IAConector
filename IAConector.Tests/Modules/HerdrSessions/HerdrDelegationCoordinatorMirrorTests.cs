using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>Lo que una delegación avisa no lo repite el espejo del tema: lo reclama al enviar y lo libera al avisar.</summary>
public partial class HerdrDelegationCoordinatorTests {

    private const string _pruebaKey = "w1:p2";
    private static readonly TimeSpan _neverStale = TimeSpan.FromDays(1);

    private readonly InMemoryHerdrTranscriptMarkStore _markStore = new();

    private async Task<HerdrMirrorWindow?> MirrorWindowAsync() {
        await Marks.EnsureLoadedAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        return Marks.Window(_pruebaKey, _transcriptFile!, () => -1, _neverStale);
    }

    [Fact]
    public async Task A_delegation_claims_its_turn_and_releases_it_when_it_reports() {
        var sut = await WorkingDirectDelegationAsync("Listo.");

        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(0, 0, false));

        await FinishTurnAsync(sut);

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Listo.");
        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(ClaudeTranscript.Size(_transcriptFile), null, false));
    }

    [Fact]
    public async Task A_message_from_the_private_chat_is_answered_there_once_and_the_topic_mirror_never_repeats_it() {
        var messages = new List<OutboundChatMessage>();
        _outboundMock.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => messages.Add(m))
            .Returns(Task.CompletedTask);
        _transcriptFile = NewTranscript();
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "¿qué hay pendiente?", new HerdrRequester(ChatChannel.Telegram, "1001", _owner, "70"));
        AppendTranscript(
            """{"type":"user","message":{"content":"¿qué hay pendiente?"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Nada pendiente."}]}}""");
        SetPrueba("working", 11);
        await sut.TickAsync();

        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(0, 0, false));

        await FinishTurnAsync(sut);
        await sut.TickAsync();

        var answer = messages.Should().ContainSingle().Subject;
        answer.ConversationId.Should().Be("1001");
        answer.ReplyToMessageId.Should().Be("70");
        answer.Text.Should().StartWith("Nada pendiente.");
        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(ClaudeTranscript.Size(_transcriptFile), null, false));
    }

    [Fact]
    public async Task A_delegation_whose_session_vanished_also_releases_its_claim() {
        var sut = await WorkingDirectDelegationAsync("Listo.");

        _herdrClientMock.Setup(x => x.ListAgentsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => [_workAgent]);
        await sut.TickAsync();

        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(ClaudeTranscript.Size(_transcriptFile), null, false));
    }

    [Fact]
    public async Task A_watch_never_claims_the_transcript() {
        _transcriptFile = NewTranscript();
        SetPrueba("blocked", 11);
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(_proceedScreen);

        await CreateSut().PresentBlockedAsync(new HerdrSession(2, _pruebaAgent, "prueba", Writable: true), ChatChannel.Telegram, "-100200:77");

        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(-1, null, false));
    }

    [Fact]
    public async Task A_new_session_without_a_transcript_when_prompted_reads_it_when_the_turn_ends() {
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "hola", _requester);
        _transcriptFile = NewTranscript(
            """{"type":"user","message":{"content":"hola"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Hola, ¿en qué te ayudo?"}]}}""");
        SetPrueba("working", 11);
        await sut.TickAsync();

        await FinishTurnAsync(sut);

        _sentTexts.Should().ContainSingle().Which.Should().Be("Hola, ¿en qué te ayudo?");
        _herdrClientMock.Verify(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.History, It.IsAny<CancellationToken>()), Times.Never);
        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(ClaudeTranscript.Size(_transcriptFile), null, false));
    }

    [Fact]
    public async Task A_release_reaches_the_store_without_waiting_for_the_mirror() {
        var sut = await WorkingDirectDelegationAsync("Listo.");

        await FinishTurnAsync(sut);

        var stored = _markStore.Rows[_pruebaKey];
        stored.ClaimFrom.Should().BeNull();
        stored.Mark.Should().Be(ClaudeTranscript.Size(_transcriptFile));
    }

    [Fact]
    public async Task A_claim_whose_release_was_lost_in_a_restart_frees_the_terminal_turns_typed_after_it() {
        _transcriptFile = NewTranscript(
            """{"type":"user","message":{"content":"explica"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Así funciona."}]}}""");
        var terminalTurnStart = ClaudeTranscript.Size(_transcriptFile);
        AppendTranscript(
            """{"type":"user","message":{"content":"y ahora en la terminal"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Hecho."}]}}""");
        await _markStore.SaveAsync(new StoredTranscriptMark { TerminalId = _pruebaKey, TranscriptFile = _transcriptFile, Mark = 0, ClaimFrom = 0, ClaimedAt = _time.GetUtcNow(), UpdatedAt = _time.GetUtcNow() });

        await CreateSut().TickAsync();

        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(terminalTurnStart, null, false));
        _markStore.Rows[_pruebaKey].ClaimFrom.Should().BeNull();
    }

    [Fact]
    public async Task A_delegation_resumed_after_a_restart_claims_its_turn_again_and_the_mirror_does_not_repeat_it() {
        var sut = await WorkingDirectDelegationAsync("Listo.");
        await sut.PersistPendingAsync();
        await _markStore.PurgeAsync(DateTimeOffset.MaxValue);

        var restarted = CreateSut();
        await restarted.TickAsync();
        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(0, 0, false));

        await FinishTurnAsync(restarted);

        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Listo.");
        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(ClaudeTranscript.Size(_transcriptFile), null, false));
    }
}
