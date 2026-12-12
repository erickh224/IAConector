using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Documents;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionTopics;
using IAConector.Application.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace IAConector.Tests.Modules.HerdrSessions;

public sealed class HerdrTurnActionsTests : IDisposable {

    private const string _owner = "1001";
    private const string _topic = "-100123:45";

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"iac-turn-actions-{Guid.NewGuid():N}");
    private readonly Guid _transcriptId = Guid.NewGuid();
    private readonly string _file;
    private readonly Mock<IChatOutboundClient> _outbound = new();
    private readonly Mock<IHerdrNotificationRouter> _router = new();
    private readonly List<OutboundChatMessage> _sent = [];
    private readonly List<OutboundChatDocument> _documents = [];
    private readonly Mock<IMarkdownPdfRenderer> _pdf = new();
    private readonly List<MarkdownPdfRequest> _pdfRequests = [];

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
        _router.Setup(x => x.IsOwner(ChatChannel.Telegram, _owner)).Returns(true);
        _pdf.SetupGet(x => x.IsAvailable).Returns(true);
        _pdf.Setup(x => x.RenderAsync(It.IsAny<MarkdownPdfRequest>(), It.IsAny<CancellationToken>()))
            .Callback<MarkdownPdfRequest, CancellationToken>((r, _) => _pdfRequests.Add(r))
            .ReturnsAsync("%PDF-1.7 fake"u8.ToArray());
    }

    public void Dispose() {
        Directory.Delete(_root, recursive: true);
    }

    private HerdrTurnActions CreateSut() {
        var options = Mock.Of<IOptionsMonitor<HerdrSessionsOptions>>(m => m.CurrentValue == new HerdrSessionsOptions { ClaudeProjectsPath = _root });
        var locator = new ClaudeTranscriptLocator(options);
        return new HerdrTurnActions(locator, [_outbound.Object], _router.Object, _pdf.Object, new ManualTimeProvider(), NullLogger<HerdrTurnActions>.Instance);
    }

    private HerdrTurnPress Press(string action, long from, long to, string user = _owner) {
        var data = HerdrTurnButtons.Encode(new HerdrTurnReference(action, _transcriptId, from, to));
        return new HerdrTurnPress(data, ChatChannel.Telegram, user, _topic, "77");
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
        reply.ConversationId.Should().Be(_topic);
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
        var ack = await CreateSut().HandleButtonAsync(new HerdrTurnPress("ht:p:../../etc:0:a", ChatChannel.Telegram, _owner, _topic, "77"));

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
    public async Task The_pdf_renders_only_that_turn_answer_and_goes_as_a_document_reply_named_after_its_heading() {
        Append(User("antes"), Assistant(Text("Respuesta vieja.")));
        var from = ClaudeTranscript.Size(_file);
        Append(
            User("compara los planes"),
            Assistant(Tool("t1", "Read", """{"file_path":"C:/repo/planes.md"}""")),
            Assistant(Text("## Planes: Pro vs Max\n\n| Plan | Precio |\n|---|---|\n| Pro | 20 |")));
        var to = ClaudeTranscript.Size(_file);
        Append(User("después"), Assistant(Text("Otra cosa.")));

        var ack = await CreateSut().HandleButtonAsync(Press(HerdrTurnButtons.PdfAction, from, to));

        ack.Should().Be("Listo.");
        var request = _pdfRequests.Should().ContainSingle().Subject;
        request.Markdown.Should().StartWith("## Planes: Pro vs Max").And.NotContain("Otra cosa").And.NotContain("Respuesta vieja");
        request.Title.Should().Be("Planes: Pro vs Max");
        var document = _documents.Should().ContainSingle().Subject;
        document.FileName.Should().Be("Planes Pro vs Max.pdf");
        document.MimeType.Should().Be("application/pdf");
        document.ReplyToMessageId.Should().Be("77");
        document.ConversationId.Should().Be(_topic);
        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Without_a_browser_the_pdf_button_explains_what_is_missing() {
        var (from, to) = TurnWithTools();
        _pdf.SetupGet(x => x.IsAvailable).Returns(false);

        await CreateSut().HandleButtonAsync(Press(HerdrTurnButtons.PdfAction, from, to));

        _sent.Should().ContainSingle().Which.Text.Should().Be(HerdrTurnActions.NoBrowserReply);
        _pdfRequests.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failed_render_is_explained_in_the_topic() {
        var (from, to) = TurnWithTools();
        _pdf.Setup(x => x.RenderAsync(It.IsAny<MarkdownPdfRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new PdfRenderingException("el navegador tardó más de 45 s en armar el PDF."));

        var ack = await CreateSut().HandleButtonAsync(Press(HerdrTurnButtons.PdfAction, from, to));

        ack.Should().Be("No pude armar el PDF.");
        _sent.Should().ContainSingle().Which.Text.Should().Be("⚠️ No pude armar el PDF: el navegador tardó más de 45 s en armar el PDF.");
        _documents.Should().BeEmpty();
    }

    [Fact]
    public async Task While_a_pdf_renders_another_pdf_press_is_turned_away_at_once_instead_of_holding_a_button_worker() {
        var (from, to) = TurnWithTools();
        var release = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pdf.Setup(x => x.RenderAsync(It.IsAny<MarkdownPdfRequest>(), It.IsAny<CancellationToken>())).Returns(release.Task);
        var sut = CreateSut();
        var press = Press(HerdrTurnButtons.PdfAction, from, to);

        var first = sut.HandleButtonAsync(press);
        var samePress = await sut.HandleButtonAsync(press);
        var otherTopic = await sut.HandleButtonAsync(press with { ConversationId = "-100123:46" });

        samePress.Should().Be("Ya lo estoy armando…");
        otherTopic.Should().Be(HerdrTurnActions.BusyPdfAck);
        _pdf.Verify(x => x.RenderAsync(It.IsAny<MarkdownPdfRequest>(), It.IsAny<CancellationToken>()), Times.Once);

        release.SetResult("%PDF-1.7 fake"u8.ToArray());
        (await first.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be("Listo.");
        (await sut.HandleButtonAsync(press with { ConversationId = "-100123:46" })).Should().Be("Listo.");
    }

    [Theory]
    [InlineData("Plan: a/b \\ c?*<>|\"x\"", "Plan a b c x.pdf")]
    [InlineData("...", "respuesta.pdf")]
    [InlineData("con\u0007control", "con control.pdf")]
    public void Pdf_file_names_drop_characters_that_are_not_allowed(string title, string expected) {
        HerdrTurnActions.PdfFileName(title).Should().Be(expected);
    }

    [Fact]
    public void Pdf_title_comes_from_the_first_heading_or_the_prompt_and_is_cut_short() {
        var turn = new ClaudeTranscriptTurn(new string('p', 200), "Sin encabezado.", 0, [], null, null, false, string.Empty);

        HerdrTurnActions.PdfTitle(turn).Should().HaveLength(HerdrTurnActions.MaxTitleChars).And.EndWith("…");
        HerdrTurnActions.PdfTitle(turn with { Prompt = null }).Should().Be("Respuesta de Claude Code");
        HerdrTurnActions.PdfTitle(turn with { Answer = "Intro\n\n# **Plan** para C# #\n" }).Should().Be("Plan para C#");
    }

    [Fact]
    public void A_comment_inside_a_code_block_is_not_taken_as_the_pdf_title() {
        var turn = new ClaudeTranscriptTurn("arregla el build", "Corre esto:\n\n```bash\n# instala dependencias\nnpm ci\n```\n\n~~~\n## tampoco\n~~~\n", 0, [], null, null, false, string.Empty);

        HerdrTurnActions.PdfTitle(turn).Should().Be("arregla el build");
        HerdrTurnActions.PdfTitle(turn with { Answer = turn.Answer + "\n## Resultado\n" }).Should().Be("Resultado");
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
