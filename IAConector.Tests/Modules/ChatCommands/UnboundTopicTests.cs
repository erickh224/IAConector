using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Domain.Tools;
using Moq;

namespace IAConector.Tests.Modules.ChatCommands;

public sealed class UnboundTopicTests : IDisposable {

    private const long _thread = 99;

    private readonly UnboundTopicFixture _fixture = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"iac-tema-{Guid.NewGuid():N}");
    private readonly string _conversation = new ChatAddress(UnboundTopicFixture.ForumChatId, _thread).ToString();

    public UnboundTopicTests() {
        Directory.CreateDirectory(Path.Combine(_root, "repo"));
        Directory.CreateDirectory(Path.Combine(_root, "otro"));
        _fixture.Options.AllowedRootPath = _root;
    }

    public void Dispose() {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task The_general_topic_a_bound_topic_and_other_chats_are_left_to_the_usual_flow() {
        await _fixture.Map.SaveAsync("Telegram", UnboundTopicFixture.ForumChatId, new SessionTopicLink("w3:p1", 45, "Soportes", SessionTopicState.Open, TerminalId: "term_a"));
        var sut = _fixture.Create();

        (await sut.TryHandleAsync(Message("hola", threadId: null))).Should().BeNull();
        (await sut.TryHandleAsync(Message("hola", threadId: 45))).Should().BeNull();
        (await sut.TryHandleAsync(Message("hola", threadId: _thread, chatId: "-1001111111111"))).Should().BeNull();
    }

    [Fact]
    public async Task The_owner_gets_one_hint_with_a_button_to_open_a_session_here() {
        var result = await _fixture.Create().TryHandleAsync(Message("hola"));

        result!.Reply.Should().Contain("no tiene una sesión de herdr").And.Contain("/nuevo <carpeta>");
        result.Keyboard!.Single().Single().Text.Should().Be("Abrir sesión aquí");
    }

    [Fact]
    public async Task The_hint_is_given_once_per_topic_and_again_after_some_hours() {
        var sut = _fixture.Create();

        var first = await sut.TryHandleAsync(Message("hola"));
        var second = await sut.TryHandleAsync(Message("¿hay alguien?"));
        _fixture.Time.Advance(UnboundTopicMemory.HintInterval);
        var later = await sut.TryHandleAsync(Message("¿y ahora?"));

        first!.Reply.Should().NotBeNull();
        second.Should().Be(ChatCommandResult.AlreadyAnswered);
        later!.Reply.Should().NotBeNull();
    }

    [Fact]
    public async Task A_hint_given_to_a_reader_does_not_hide_the_button_from_the_owner() {
        _fixture.Role = ChatRoles.Reader;
        var reader = await _fixture.Create().TryHandleAsync(Message("hola"));
        _fixture.Role = ChatRoles.Owner;

        var owner = await _fixture.Create().TryHandleAsync(Message("¿y la sesión?"));
        var ownerAgain = await _fixture.Create().TryHandleAsync(Message("¿hola?"));

        reader!.Keyboard.Should().BeNull();
        owner!.Keyboard!.Single().Single().Text.Should().Be("Abrir sesión aquí");
        ownerAgain.Should().Be(ChatCommandResult.AlreadyAnswered);
    }

    [Theory]
    [InlineData(ChatRoles.Reader)]
    [InlineData(ChatRoles.Operator)]
    public async Task Someone_who_cannot_open_sessions_is_only_told_the_topic_has_none(string role) {
        _fixture.Role = role;

        var result = await _fixture.Create().TryHandleAsync(Message("hola"));

        result!.Reply.Should().Be("ℹ️ Este tema no tiene una sesión de herdr, así que no hago nada con lo que escribas aquí.");
        result.Keyboard.Should().BeNull();
    }

    [Fact]
    public async Task When_opening_sessions_from_the_chat_is_off_the_hint_says_how_to_turn_it_on() {
        _fixture.Options.AllowCreateSessions = false;

        var result = await _fixture.Create().TryHandleAsync(Message("hola"));

        result!.Reply.Should().Contain("\"AllowCreateSessions\": true");
        result.Keyboard.Should().BeNull();
    }

    [Fact]
    public async Task When_herdr_is_off_the_hint_says_so() {
        _fixture.Options.Enabled = false;

        var result = await _fixture.Create().TryHandleAsync(Message("hola"));

        result!.Reply.Should().Contain("Herdr:Enabled");
        result.Keyboard.Should().BeNull();
    }

    [Fact]
    public async Task Tabs_without_a_topic_are_offered_to_be_linked_here() {
        var deleted = Session(1, "w3:p1", "term_a", "Soportes");
        var withTopic = Session(2, "w3:p2", "term_b", "Api");
        var neverSynced = Session(3, "w3:p3", "term_c", "Docs");
        await _fixture.Map.SaveAsync("Telegram", UnboundTopicFixture.ForumChatId, new SessionTopicLink("w3:p1", 40, "w3 · Soportes", SessionTopicState.Silenced, true, "term_a"));
        await _fixture.Map.SaveAsync("Telegram", UnboundTopicFixture.ForumChatId, new SessionTopicLink("w3:p2", 41, "w3 · Api", SessionTopicState.Open, TerminalId: "term_b"));
        _fixture.Sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([deleted, withTopic, neverSynced]);
        _fixture.Options.AllowCreateSessions = false;

        var result = await _fixture.Create().TryHandleAsync(Message("hola"));

        result!.Keyboard!.Select(row => row.Single().Text).Should().Equal("Vincular «Soportes»", "Vincular «Docs»");
    }

    [Fact]
    public async Task Open_here_shows_the_known_folders_and_waits_for_a_typed_one() {
        var sut = _fixture.Create();
        var open = OpenButton(await sut.TryHandleAsync(Message("hola")));

        var outcome = await sut.HandleButtonAsync(Presser(), open);

        outcome.ReplacementText.Should().Contain("¿En qué carpeta");
        outcome.ReplacementButtons!.Select(b => b.Text).Should().BeEquivalentTo("📁 repo", "📁 otro");
        _fixture.Memory.IsAwaitingFolder(_conversation, "1001", _fixture.Time.GetUtcNow()).Should().BeTrue();
    }

    [Fact]
    public async Task Picking_a_folder_opens_the_session_bound_to_this_topic_with_its_name() {
        var sut = _fixture.Create();
        var open = OpenButton(await sut.TryHandleAsync(Message("hola", topicName: "Mi tema")));
        var folders = await sut.HandleButtonAsync(Presser(), open);
        var repo = folders.ReplacementButtons!.Single(b => b.Text == "📁 repo").CallbackData;
        _fixture.Creator.OnCreateInTopic = topic => _fixture.Map.SaveAsync("Telegram", UnboundTopicFixture.ForumChatId, new SessionTopicLink("w9:p1", topic.ThreadId, "Mi tema", SessionTopicState.Open));

        var outcome = await sut.HandleButtonAsync(Presser(), repo);

        _fixture.Creator.InTopic.Should().ContainSingle().Which.Should().Be((Path.Combine(_root, "repo"), new ForumTopicTarget(_thread, "Mi tema")));
        outcome.ReplacementText.Should().Be("✅ Abrí aquí");
        outcome.Ack.Should().Be("Sesión abierta.");
        _fixture.Memory.IsAwaitingFolder(_conversation, "1001", _fixture.Time.GetUtcNow()).Should().BeFalse();
    }

    [Fact]
    public async Task After_open_here_a_typed_folder_opens_the_session_in_this_topic() {
        var sut = _fixture.Create();
        await sut.HandleButtonAsync(Presser(), OpenButton(await sut.TryHandleAsync(Message("hola"))));

        var result = await sut.TryHandleAsync(Message("otro Docs"));

        result!.Reply.Should().Be("✅ Abrí aquí");
        _fixture.Creator.InTopic.Should().ContainSingle().Which.Should().Be(("otro Docs", new ForumTopicTarget(_thread, null)));
    }

    [Fact]
    public async Task Linking_a_tab_binds_it_to_this_topic() {
        var session = Session(1, "w3:p1", "term_a", "Soportes");
        _fixture.Sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([session]);
        _fixture.Sessions.Setup(x => x.FindAsync("term_a", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        _fixture.Topics.Setup(x => x.BindExistingAsync(session, _thread, "Soportes", It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var sut = _fixture.Create();
        var hint = await sut.TryHandleAsync(Message("hola"));
        var link = hint!.Keyboard!.Single(row => row.Single().Text.StartsWith("Vincular")).Single().CallbackData;

        var outcome = await sut.HandleButtonAsync(Presser(), link);

        outcome.ReplacementText.Should().StartWith("🔗 Vinculé «Soportes»");
        _fixture.Topics.Verify(x => x.BindExistingAsync(session, _thread, "Soportes", It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Only_who_got_the_hint_can_press_its_buttons() {
        var sut = _fixture.Create();
        var open = OpenButton(await sut.TryHandleAsync(Message("hola")));

        var outcome = await sut.HandleButtonAsync(Presser("2002"), open);

        outcome.ReplacementText.Should().BeNull();
        outcome.Ack.Should().Contain("Solo quien escribió");
    }

    [Fact]
    public async Task A_button_pressed_after_losing_the_owner_role_does_nothing() {
        var sut = _fixture.Create();
        var open = OpenButton(await sut.TryHandleAsync(Message("hola")));
        _fixture.Role = ChatRoles.Reader;

        var outcome = await _fixture.Create().HandleButtonAsync(Presser(), open);

        outcome.Ack.Should().Contain("Solo el owner");
        _fixture.Creator.InTopic.Should().BeEmpty();
    }

    [Fact]
    public async Task A_button_on_a_topic_that_got_a_session_meanwhile_says_so() {
        var sut = _fixture.Create();
        var open = OpenButton(await sut.TryHandleAsync(Message("hola")));
        await _fixture.Map.SaveAsync("Telegram", UnboundTopicFixture.ForumChatId, new SessionTopicLink("w3:p1", _thread, "x", SessionTopicState.Open));

        var outcome = await sut.HandleButtonAsync(Presser(), open);

        outcome.ReplacementText.Should().Contain("ya tiene una sesión");
    }

    private static string OpenButton(ChatCommandResult? hint) {
        return hint!.Keyboard!.First().Single(b => b.Text == "Abrir sesión aquí").CallbackData;
    }

    private InboundChatMessage Message(string text, long? threadId = _thread, string? chatId = null, string? topicName = null) {
        return new InboundChatMessage {
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = new ChatAddress(chatId ?? UnboundTopicFixture.ForumChatId, threadId).ToString(),
            ThreadId = threadId,
            Sender = new ChatUser { Id = "1001" },
            Text = text,
            TopicName = topicName
        };
    }

    private InboundChatMessage Presser(string userId = "1001") {
        return new InboundChatMessage {
            MessageId = "callback:1",
            Channel = ChatChannel.Telegram,
            ConversationId = _conversation,
            ThreadId = _thread,
            Sender = new ChatUser { Id = userId }
        };
    }

    private HerdrSession Session(int number, string paneId, string terminalId, string label) {
        return new HerdrSession(number, new HerdrAgent(paneId, "w3", $"w3:t{number}", "claude", "idle", "Claude Code", _root, false, TerminalId: terminalId), label, true);
    }
}
