using FluentAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

public sealed class HerdrTurnActionsTests : IDisposable {

    private const string Owner = "1001";
    private const string Topic = "-100123:45";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"iac-turn-actions-{Guid.NewGuid():N}");
    private readonly Guid _transcriptId = Guid.NewGuid();
    private readonly string _file;
    private readonly Mock<IChatOutboundClient> _outbound = new();
    private readonly Mock<IHerdrNotificationRouter> _router = new();
    private readonly List<OutboundChatMessage> _sent = [];
    private readonly List<OutboundChatDocument> _documents = [];

    public HerdrTurnActionsTests() {
        Directory.CreateDirectory(Path.Combine(_root, "C--repo"));
        _file = Path.Combine(_root, "C--repo", $"{_transcriptId:D}.jsonl");
        File.WriteAllText(_file, string.Empty);
        _outbound.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _outbound.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => _sent.Add(m))
            .Returns(Task.CompletedTask);
        _outbound.Setup(x => x.SendDocumentAsync(It.IsAny<OutboundChatDocument>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatDocument, CancellationToken>((d, _) => _documents.Add(d))
            .Returns(Task.CompletedTask);
        _router.Setup(x => x.IsOwner(ChatChannel.Telegram, Owner)).Returns(true);
    }

    public void Dispose() {
        Directory.Delete(_root, recursive: true);
    }

    private HerdrTurnActions CreateSut() {
        var options = Mock.Of<IOptionsMonitor<HerdrSessionsOptions>>(m => m.CurrentValue == new HerdrSessionsOptions { ClaudeProjectsPath = _root });
        var locator = new ClaudeTranscriptLocator(options);
        return new HerdrTurnActions(locator, [_outbound.Object], _router.Object, NullLogger<HerdrTurnActions>.Instance);
    }

    private HerdrTurnPress Press(string action, long from, long to, string user = Owner) {
        var data = HerdrTurnButtons.Encode(new HerdrTurnReference(action, _transcriptId, from, to));
        return new HerdrTurnPress(data, ChatChannel.Telegram, user, Topic, "77");
    }

    private (long From, long To) TurnWithTools() {
        Append(User("antes"), Assistant(Tool("t0", "Read", """{"file_path":"C:/repo/Viejo.cs"}""")));
        var from = ClaudeTranscript.Size(_file);
        Append(
            User("arregla el build"),
            Assistant(Tool("t1", "Read", """{"file_path":"C:/repo/a.cs"}""")),
            Assistant(Tool("t2", "Read", """{"file_path":"C:/repo/a.cs"}""")),
            Assistant(Tool("t3", "Edit", """{"file_path":"C:/repo/a.cs"}""")),
            Assistant(Tool("t4", "Bash", """{"command":"echo `whoami` && dotnet build"}""")),
            Assistant(Text("Listo.")));
        var to = ClaudeTranscript.Size(_file);
        Append(User("después"), Assistant(Tool("t5", "Write", """{"file_path":"C:/repo/b.cs"}""")));
        return (from, to);
    }

    [Fact]
    public async Task Steps_go_as_a_silent_reply_listing_only_that_turn_with_repeats_folded() {
        var (from, to) = TurnWithTools();

        var ack = await CreateSut().HandleButtonAsync(Press(HerdrTurnButtons.StepsAction, from, to));

        ack.Should().Be("Listo.");
        var reply = _sent.Should().ContainSingle().Subject;
        reply.ConversationId.Should().Be(Topic);
        reply.ReplyToMessageId.Should().Be("77");
        reply.Silent.Should().BeTrue();
        reply.Text.Should().Be("🔍 4 pasos\n\n📖 Read: `a.cs` ×2\n✏️ Edit: `a.cs`\n🖥️ Bash: `echo 'whoami' && dotnet build`");
    }

    [Fact]
    public async Task Only_an_owner_can_use_the_buttons() {
        var (from, to) = TurnWithTools();

        var ack = await CreateSut().HandleButtonAsync(Press(HerdrTurnButtons.StepsAction, from, to, user: "2002"));

        ack.Should().Contain("Solo el owner");
        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_forged_button_is_rejected_without_reading_anything() {
        var ack = await CreateSut().HandleButtonAsync(new HerdrTurnPress("ht:p:../../etc:0:a", ChatChannel.Telegram, Owner, Topic, "77"));

        ack.Should().Be("Botón inválido.");
        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_transcript_that_is_gone_or_shorter_than_the_turn_is_explained() {
        var (from, to) = TurnWithTools();
        var sut = CreateSut();

        (await sut.HandleButtonAsync(Press(HerdrTurnButtons.StepsAction, from, ClaudeTranscript.Size(_file) + 10))).Should().Be("No encontré el turno.");
        File.Delete(_file);
        (await sut.HandleButtonAsync(Press(HerdrTurnButtons.StepsAction, from, to))).Should().Be("No encontré el turno.");

        _sent.Should().HaveCount(2).And.OnlyContain(m => m.Text.StartsWith("⚠️ Ya no encuentro el transcript"));
    }

    [Fact]
    public void A_turn_without_tools_says_so_and_a_long_list_is_capped() {
        HerdrTurnActions.FormatSteps([]).Should().Be("🔍 Este turno no usó herramientas.");

        var many = Enumerable.Range(0, HerdrTurnActions.MaxListedSteps + 30).Select(i => new ClaudeToolStep("Read", $"f{i}.cs", "📖")).ToList();
        var text = HerdrTurnActions.FormatSteps(many);

        text.Should().StartWith($"🔍 {many.Count} pasos").And.EndWith("… y 30 más");
        text.Split('\n').Count(l => l.StartsWith("📖")).Should().Be(HerdrTurnActions.MaxListedSteps);
    }

    private void Append(params string[] lines) {
        File.AppendAllText(_file, string.Concat(lines.Select(l => l + "\n")));
    }

    private static string User(string text) {
        return "{\"type\":\"user\",\"message\":{\"content\":" + System.Text.Json.JsonSerializer.Serialize(text) + "}}";
    }

    private static string Assistant(string block) {
        return "{\"type\":\"assistant\",\"message\":{\"content\":[" + block + "]}}";
    }

    private static string Text(string text) {
        return "{\"type\":\"text\",\"text\":" + System.Text.Json.JsonSerializer.Serialize(text) + "}";
    }

    private static string Tool(string id, string name, string input) {
        return $$"""{"type":"tool_use","id":"{{id}}","name":"{{name}}","input":{{input}}}""";
    }
}
