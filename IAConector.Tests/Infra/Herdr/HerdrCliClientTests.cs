using System.ComponentModel;
using AwesomeAssertions;
using IAConector.Abstractions.Herdr;
using IAConector.Infra.Herdr;
using IAConector.Infra.Herdr.Options;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;

namespace IAConector.Tests.Infra.Herdr;

public class HerdrCliClientTests {

    private readonly FakeHerdrProcessRunner _runner = new();

    private HerdrCliClient CreateSut() {
        var options = new HerdrClientOptions { ExecutablePath = "herdr", TimeoutSeconds = 15 };
        return new HerdrCliClient(new StaticOptions<HerdrClientOptions>(options), _runner, NullLogger<HerdrCliClient>.Instance);
    }

    [Fact]
    public async Task ServerNotRunning_SaysHerdrIsNotRunning() {
        _runner.Result = new HerdrProcessResult(1, string.Empty,
            """{"id":"cli:agent:list","error":{"code":"server_not_running","message":"no herdr server is running at C:\\herdr.sock; run `herdr session attach x` to start or attach it"}}""");

        var act = () => CreateSut().ListAgentsAsync();

        var error = (await act.Should().ThrowAsync<HerdrException>()).Which;
        error.Kind.Should().Be(HerdrErrorKind.NotRunning);
        error.Message.Should().Be("herdr no está corriendo");
    }

    [Theory]
    [InlineData("agent_not_found")]
    [InlineData("pane_not_found")]
    public async Task MissingPaneOrAgent_SaysThePaneNoLongerExists(string code) {
        _runner.Result = new HerdrProcessResult(1, string.Empty, $$"""{"error":{"code":"{{code}}","message":"agent target w1:p9 not found"},"id":"cli:agent:read"}""");

        var act = () => CreateSut().ReadAsync("w1:p9", 10, HerdrReadSource.History);

        var error = (await act.Should().ThrowAsync<HerdrException>()).Which;
        error.Kind.Should().Be(HerdrErrorKind.PaneNotFound);
        error.Message.Should().Be("el panel ya no existe");
    }

    [Fact]
    public async Task MissingTab_SaysTheTabNoLongerExists() {
        _runner.Result = new HerdrProcessResult(1, string.Empty, """{"error":{"code":"tab_not_found","message":"tab w1:t9 not found"}}""");

        var act = () => CreateSut().CloseTabAsync("w1:t9");

        (await act.Should().ThrowAsync<HerdrException>()).Which.Kind.Should().Be(HerdrErrorKind.TabNotFound);
    }

    [Fact]
    public async Task OtherJsonError_ShowsOnlyTheFirstLineOfItsMessage() {
        _runner.Result = new HerdrProcessResult(1, string.Empty, "{\"error\":{\"code\":\"busy\",\"message\":\"the pane is busy\\nstack line 1\\nstack line 2\"}}");

        var act = () => CreateSut().ListTabsAsync();

        var error = (await act.Should().ThrowAsync<HerdrException>()).Which;
        error.Kind.Should().Be(HerdrErrorKind.Failed);
        error.Message.Should().Be("error de herdr: the pane is busy");
    }

    [Fact]
    public async Task PlainTextStderr_ShowsItsFirstLineTrimmed() {
        _runner.Result = new HerdrProcessResult(2, string.Empty, "\n   error: unexpected argument '--bogus' found   \n\n  tip: to pass '--bogus' as a value, use '-- --bogus'\nUsage: herdr agent list\n");

        var act = () => CreateSut().ListAgentsAsync();

        var error = (await act.Should().ThrowAsync<HerdrException>()).Which;
        error.Message.Should().Be("error de herdr: error: unexpected argument '--bogus' found");
        error.Message.Should().NotContain("\n");
    }

    [Fact]
    public async Task LongStderrLine_IsCut() {
        _runner.Result = new HerdrProcessResult(1, string.Empty, new string('x', 500));

        var act = () => CreateSut().ListAgentsAsync();

        (await act.Should().ThrowAsync<HerdrException>()).Which.Message.Length.Should().BeLessThan(230);
    }

    [Fact]
    public async Task EmptyStderr_SaysTheExitCode() {
        _runner.Result = new HerdrProcessResult(7, string.Empty, "  ");

        var act = () => CreateSut().ListAgentsAsync();

        (await act.Should().ThrowAsync<HerdrException>()).Which.Message.Should().Be("error de herdr: terminó con código 7");
    }

    [Fact]
    public async Task Timeout_SaysHowLongItWaited() {
        _runner.Exception = new TimeoutException();

        var act = () => CreateSut().ListAgentsAsync();

        var error = (await act.Should().ThrowAsync<HerdrException>()).Which;
        error.Kind.Should().Be(HerdrErrorKind.Timeout);
        error.Message.Should().Be("herdr no respondió en 15 s");
    }

    [Fact]
    public async Task StartAgent_UsesItsLongerTimeout() {
        _runner.Exception = new TimeoutException();

        var act = () => CreateSut().StartAgentAsync("w1:p1", "nuevo");

        (await act.Should().ThrowAsync<HerdrException>()).Which.Message.Should().Be("herdr no respondió en 75 s");
        _runner.Timeouts.Should().Equal(TimeSpan.FromSeconds(75));
    }

    [Fact]
    public async Task MissingExecutable_SaysWhereItLooked() {
        _runner.Exception = new Win32Exception(2);

        var act = () => CreateSut().ListAgentsAsync();

        var error = (await act.Should().ThrowAsync<HerdrException>()).Which;
        error.Kind.Should().Be(HerdrErrorKind.NotInstalled);
        error.Message.Should().Be("no se encontró herdr en 'herdr'");
    }

    [Fact]
    public async Task CallerCancellation_IsNotTranslated() {
        _runner.Exception = new OperationCanceledException();

        var act = () => CreateSut().ListAgentsAsync();

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task HerdrErrors_AreStillInvalidOperationExceptions() {
        _runner.Result = new HerdrProcessResult(1, string.Empty, "boom");

        var act = () => CreateSut().ListAgentsAsync();

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task BrokenJsonOnSuccess_RaisesInvalidResponse() {
        _runner.Result = new HerdrProcessResult(0, "{\"result\":{\"agents\":[", string.Empty);

        var act = () => CreateSut().ListAgentsAsync();

        var error = (await act.Should().ThrowAsync<HerdrException>()).Which;
        error.Kind.Should().Be(HerdrErrorKind.InvalidResponse);
        error.Message.Should().Be("herdr devolvió una respuesta que no se pudo leer");
    }

    [Fact]
    public async Task ListAgents_RunsAgentList() {
        _runner.Result = new HerdrProcessResult(0, """{"result":{"agents":[{"pane_id":"w1:p1"}]}}""", string.Empty);

        var agents = await CreateSut().ListAgentsAsync();

        agents.Should().ContainSingle().Which.PaneId.Should().Be("w1:p1");
        _runner.Calls.Should().ContainSingle().Which.Should().Equal("agent", "list");
    }

    [Fact]
    public async Task Read_PassesSourceLinesAndTextFormat() {
        await CreateSut().ReadAsync("w1:p1", 40, HerdrReadSource.Visible);
        await CreateSut().ReadAsync("w1:p1", 12, HerdrReadSource.History);

        _runner.Calls[0].Should().Equal("agent", "read", "w1:p1", "--source", "visible", "--lines", "40", "--format", "text");
        _runner.Calls[1].Should().Equal("agent", "read", "w1:p1", "--source", "recent-unwrapped", "--lines", "12", "--format", "text");
    }

    [Fact]
    public async Task Prompt_ShieldsTextThatLooksLikeAFlag() {
        await CreateSut().PromptAsync("w1:p1", "  --help me  ");

        _runner.Calls.Single().Should().Equal("agent", "prompt", "w1:p1", "Instrucción: --help me");
    }

    [Theory]
    [InlineData("revisa\u001b[Z el modo", "revisa[Z el modo")]
    [InlineData("corta\u0003aquí", "cortaaquí")]
    [InlineData("borra\u007f\u009bnada", "borranada")]
    [InlineData("párrafo\u2028otro\u2029fin\u0085ya", "párrafo\notro\nfin\nya")]
    [InlineData("línea 1\r\n\tlínea 2\rlínea 3", "línea 1\n\tlínea 2\nlínea 3")]
    [InlineData("\u001b-- help", "Instrucción: -- help")]
    public async Task Prompt_RemovesControlCharactersButKeepsLinesAndTabs(string text, string expected) {
        await CreateSut().PromptAsync("w1:p1", text);

        _runner.Calls.Single()[3].Should().Be(expected);
    }

    [Theory]
    [InlineData("\u001b\u0003")]
    [InlineData(" \u009b\n\t ")]
    public async Task Prompt_WithoutVisibleText_DoesNotCallHerdr(string text) {
        var act = () => CreateSut().PromptAsync("w1:p1", text);

        await act.Should().ThrowAsync<InvalidOperationException>();
        _runner.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task SendKeys_PassesEachKeyAsItsOwnArgument() {
        await CreateSut().SendKeysAsync("w1:p1", ["Down", "Enter"]);

        _runner.Calls.Single().Should().Equal("agent", "send-keys", "w1:p1", "Down", "Enter");
    }

    [Fact]
    public async Task SendText_WritesLiteralTextToThePane() {
        await CreateSut().TypeWithoutSubmittingAsync("w1:p1", "usa la rama develop");

        _runner.Calls.Single().Should().Equal("pane", "send-text", "w1:p1", "usa la rama develop");
    }

    [Fact]
    public async Task SendText_KeepsTextThatLooksLikeAFlagAsIs() {
        await CreateSut().TypeWithoutSubmittingAsync("w1:p1", "--help");

        _runner.Calls.Single().Should().Equal("pane", "send-text", "w1:p1", "--help");
    }

    [Fact]
    public async Task SendText_TurnsLineBreaksIntoSpacesSoNothingIsSubmitted() {
        await CreateSut().TypeWithoutSubmittingAsync("w1:p1", "primera línea  \r\n   segunda\nfinal\r");

        _runner.Calls.Single()[3].Should().Be("primera línea segunda final ");
    }

    [Theory]
    [InlineData("\u001b[Zcambia", "[Zcambia")]
    [InlineData("corta\u0003aquí", "cortaaquí")]
    [InlineData("fin\u0004", "fin")]
    [InlineData("tecla\u001bOMenter", "teclaOMenter")]
    [InlineData("borra\u007f\u009bnada", "borranada")]
    [InlineData("columna\tsiguiente", "columna siguiente")]
    [InlineData("párrafo\u2028otro\u2029fin", "párrafo otro fin")]
    public async Task SendText_RemovesControlCharactersSoTheTerminalDoesNotTakeThemAsKeys(string text, string expected) {
        await CreateSut().TypeWithoutSubmittingAsync("w1:p1", text);

        _runner.Calls.Single()[3].Should().Be(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u001b\u0003\t")]
    public async Task SendText_WithoutVisibleText_DoesNotCallHerdr(string text) {
        var act = () => CreateSut().TypeWithoutSubmittingAsync("w1:p1", text);

        await act.Should().ThrowAsync<ArgumentException>();
        _runner.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task CreateTab_PassesWorkspaceCwdLabelAndNoFocus() {
        _runner.Result = new HerdrProcessResult(0, """{"result":{"root_pane":{"pane_id":"w2:p5"}}}""", string.Empty);

        var paneId = await CreateSut().CreateTabAsync("w2", @"C:\repos\x", "Nueva");

        paneId.Should().Be("w2:p5");
        _runner.Calls.Single().Should().Equal("tab", "create", "--workspace", "w2", "--cwd", @"C:\repos\x", "--label", "Nueva", "--no-focus");
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task CreateTab_WithoutWorkspace_LeavesTheChoiceToHerdr(string workspaceId) {
        _runner.Result = new HerdrProcessResult(0, """{"result":{"root_pane":{"pane_id":"w1:p2"}}}""", string.Empty);

        await CreateSut().CreateTabAsync(workspaceId, @"C:\repos\x", "Nueva");

        _runner.Calls.Single().Should().Equal("tab", "create", "--cwd", @"C:\repos\x", "--label", "Nueva", "--no-focus");
    }

    internal sealed class FakeHerdrProcessRunner : IHerdrProcessRunner {
        public HerdrProcessResult Result { get; set; } = new(0, """{"result":{}}""", string.Empty);

        public Exception? Exception { get; set; }

        public List<string[]> Calls { get; } = [];

        public List<TimeSpan> Timeouts { get; } = [];

        public Task<HerdrProcessResult> RunAsync(string executablePath, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) {
            Calls.Add([.. arguments]);
            Timeouts.Add(timeout);
            return Exception != null ? Task.FromException<HerdrProcessResult>(Exception) : Task.FromResult(Result);
        }
    }
}
