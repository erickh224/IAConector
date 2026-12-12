using AwesomeAssertions;
using IAConector.Abstractions.Herdr;
using IAConector.Application.Modules.HerdrSessions;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

public partial class HerdrDelegationCoordinatorTests {

    private static HerdrRequester FromMessage => _requester with { MessageId = "77" };

    [Fact]
    public async Task A_retried_job_with_the_same_message_is_not_typed_again() {
        var sut = CreateSut();

        var first = await sut.DelegateDirectAsync("2", "explica", FromMessage);
        var retried = await sut.DelegateDirectAsync("2", "explica", FromMessage);

        retried.Id.Should().Be(first.Id);
        retried.Queued.Should().BeFalse();
        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "explica", It.IsAny<CancellationToken>()), Times.Once);
        _store.Rows.Should().ContainSingle();
    }

    [Fact]
    public async Task The_same_text_in_another_message_is_a_new_instruction() {
        var sut = CreateSut();

        var first = await sut.DelegateDirectAsync("2", "explica", FromMessage);
        var second = await sut.DelegateDirectAsync("2", "explica", _requester with { MessageId = "78" });

        second.Id.Should().NotBe(first.Id);
        second.Queued.Should().BeTrue();
    }

    [Fact]
    public async Task One_message_can_send_the_same_instruction_to_two_sessions() {
        _options.WritableSessionNames = ["prueba", "Soportes"];
        var sut = CreateSut();

        var toPrueba = await sut.DelegateDirectAsync("2", "haz git pull", FromMessage);
        var toWork = await sut.DelegateDirectAsync("1", "haz git pull", FromMessage);

        toWork.Id.Should().NotBe(toPrueba.Id);
        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "haz git pull", It.IsAny<CancellationToken>()), Times.Once);
        _herdrClientMock.Verify(x => x.PromptAsync("w1:p1", "haz git pull", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_retried_job_after_the_turn_ended_is_not_typed_again() {
        _transcriptFile = NewTranscript();
        var sut = CreateSut();
        var first = await sut.DelegateDirectAsync("2", "explica", FromMessage);
        AppendTranscript(
            """{"type":"user","message":{"content":"explica"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Listo."}]}}""");
        SetPrueba("working", 11);
        await sut.TickAsync();
        await FinishTurnAsync(sut);

        var retried = await sut.DelegateDirectAsync("2", "explica", FromMessage);

        retried.Id.Should().Be(first.Id);
        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task The_delegation_is_saved_as_typing_before_the_text_reaches_the_session() {
        string? storedWhileTyping = null;
        _herdrClientMock.Setup(x => x.PromptAsync("w1:p2", "explica", It.IsAny<CancellationToken>()))
            .Callback(() => storedWhileTyping = _store.Rows.Values.Single().State)
            .Returns(Task.CompletedTask);

        await CreateSut().DelegateDirectAsync("2", "explica", FromMessage);

        storedWhileTyping.Should().Be("Typing");
        _store.Rows.Values.Single().State.Should().Be("Sent");
    }

    [Fact]
    public async Task After_a_cut_while_typing_a_prompt_already_in_the_transcript_is_not_typed_again() {
        await CutWhileTypingAsync();
        AppendTranscript(
            """{"type":"user","message":{"content":"explica"}}""",
            """{"type":"assistant","message":{"content":[{"type":"text","text":"Listo."}]}}""");

        var restarted = CreateSut();
        await restarted.TickAsync();
        _time.Advance(TimeSpan.FromSeconds(_options.DelegationStartGraceSeconds));
        await FinishTurnAsync(restarted);

        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        _sentTexts.Should().ContainSingle().Which.Should().StartWith("Listo.");
    }

    [Fact]
    public async Task After_a_cut_while_typing_a_working_agent_means_it_arrived() {
        await CutWhileTypingAsync();
        SetPrueba("working", 11);

        await CreateSut().TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        _store.Rows.Values.Single().State.Should().Be("Sent");
    }

    [Fact]
    public async Task After_a_cut_while_typing_an_unknown_agent_state_waits_instead_of_assuming_it_arrived() {
        await CutWhileTypingAsync();
        SetPrueba("unknown", 11);
        Screen("> ");

        var restarted = CreateSut();
        await restarted.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        _store.Rows.Values.Single().State.Should().Be("Typing");

        SetPrueba("idle", 12);
        await restarted.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "explica", It.IsAny<CancellationToken>()), Times.Exactly(2));
        _store.Rows.Values.Single().State.Should().Be("Sent");
    }

    [Fact]
    public async Task After_a_cut_while_typing_a_prompt_seen_nowhere_is_typed_once_more() {
        await CutWhileTypingAsync();
        Screen("> ");

        var restarted = CreateSut();
        await restarted.TickAsync();
        await restarted.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync("w1:p2", "explica", It.IsAny<CancellationToken>()), Times.Exactly(2));
        _store.Rows.Values.Single().State.Should().Be("Sent");
    }

    [Fact]
    public async Task After_a_cut_while_typing_a_prompt_left_on_screen_is_not_repeated_and_the_sender_is_told() {
        await CutWhileTypingAsync();
        Screen("╭──────╮\n│ > explica │\n╰──────╯");

        await CreateSut().TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        _sentTexts.Should().ContainSingle().Which.Should().Contain("No sé si tu instrucción llegó").And.Contain("/leer 2");
        _store.Rows.Values.Single().EndedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task A_job_retried_after_a_restart_finds_the_delegation_cut_while_typing() {
        await CutWhileTypingAsync();
        SetPrueba("working", 11);

        var retried = await CreateSut().DelegateDirectAsync("2", "explica", FromMessage);

        retried.Id.Should().Be(_store.Rows.Keys.Single());
        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_queued_copy_taken_while_the_store_was_down_is_dropped_when_the_original_loads() {
        await CutWhileTypingAsync();
        _store.FailLoads = true;
        var restarted = CreateSut();
        var copy = await restarted.DelegateDirectAsync("2", "explica", FromMessage);
        copy.Queued.Should().BeTrue();

        _store.FailLoads = false;
        _time.Advance(TimeSpan.FromMinutes(1));
        SetPrueba("working", 11);
        await restarted.TickAsync();

        _herdrClientMock.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        restarted.ListActive().Should().ContainSingle().Which.Id.Should().NotBe(copy.Id);
    }

    /// <summary>herdr no respondió mientras escribía: el bot se reinicia con la delegación guardada como Typing.</summary>
    private async Task CutWhileTypingAsync() {
        _transcriptFile = NewTranscript();
        _herdrClientMock.Setup(x => x.PromptAsync("w1:p2", "explica", It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("herdr no respondió"));
        var act = () => CreateSut().DelegateDirectAsync("2", "explica", FromMessage);
        await act.Should().ThrowAsync<TimeoutException>();
        _store.Rows.Values.Single().State.Should().Be("Typing");
        _herdrClientMock.Setup(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
    }

    private void Screen(string text) {
        _herdrClientMock.Setup(x => x.ReadAsync("w1:p2", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(text);
    }
}
