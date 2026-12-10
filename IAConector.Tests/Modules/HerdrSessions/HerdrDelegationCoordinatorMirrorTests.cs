using FluentAssertions;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Herdr;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>Lo que una delegación avisa no lo repite el espejo del tema: lo reclama al enviar y lo libera al avisar.</summary>
public partial class HerdrDelegationCoordinatorTests {

    private const string PruebaKey = "w1:p2";
    private static readonly TimeSpan NeverStale = TimeSpan.FromDays(1);

    private async Task<HerdrMirrorWindow?> MirrorWindowAsync() {
        await Marks.EnsureLoadedAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        return Marks.Window(PruebaKey, _transcriptFile!, () => -1, NeverStale);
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
    public async Task A_dropped_delegation_also_releases_its_claim() {
        var sut = await WorkingDirectDelegationAsync("Listo.");

        await sut.CloseSessionAsync("2");

        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(ClaudeTranscript.Size(_transcriptFile), null, false));
    }

    [Fact]
    public async Task A_watch_never_claims_the_transcript() {
        _transcriptFile = NewTranscript();
        SetPrueba("blocked", 11);
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(ProceedScreen);

        await CreateSut().PresentBlockedAsync(new HerdrSession(2, _pruebaAgent, "prueba", Writable: true), ChatChannel.Telegram, "-100200:77");

        (await MirrorWindowAsync()).Should().Be(new HerdrMirrorWindow(-1, null, false));
    }

    [Fact]
    public async Task A_new_session_without_a_transcript_when_prompted_reads_it_when_the_turn_ends() {
        var sut = CreateSut();
        await sut.DelegateDirectAsync("2", "hola", Requester);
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
}
