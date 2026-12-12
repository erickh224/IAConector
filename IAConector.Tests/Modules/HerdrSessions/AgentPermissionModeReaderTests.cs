using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Tests.Modules.HerdrSessions;

public class AgentPermissionModeReaderTests {

    [Theory]
    [InlineData("  ⏵⏵ auto mode on (shift+tab to cycle)", AgentPermissionMode.Auto)]
    [InlineData("  ⏵⏵ accept edits on (shift+tab to cycle)", AgentPermissionMode.AcceptEdits)]
    [InlineData("  ⏸ plan mode on (shift+tab to cycle)", AgentPermissionMode.Plan)]
    [InlineData("  ⏵⏵ bypass permissions on (shift+tab to cycle)", AgentPermissionMode.Bypass)]
    [InlineData("  ? for shortcuts", AgentPermissionMode.Manual)]
    [InlineData("  ⏸ manual mode on", AgentPermissionMode.Manual)]
    public void Detect_ReadsModeFromFooter(string footer, AgentPermissionMode expected) {
        var screen = $"● Listo.\n\n❯ \n──────────\n  Opus 5.5 · 5 h 4%\n{footer}\n";

        AgentPermissionModeReader.Detect(screen).Should().Be(expected);
    }

    [Fact]
    public void Detect_IgnoresMarkersInConversationAboveFooter() {
        var screen = "● Te explico: el auto mode on se activa con shift+tab.\n" + string.Join("\n", Enumerable.Repeat("● línea", 8)) + "\n❯ \n  ? for shortcuts";

        AgentPermissionModeReader.Detect(screen).Should().Be(AgentPermissionMode.Manual);
    }

    [Theory]
    [InlineData("auto", true, AgentPermissionMode.Auto)]
    [InlineData("Automático", true, AgentPermissionMode.Auto)]
    [InlineData("manual", true, AgentPermissionMode.Manual)]
    [InlineData("plan", false, AgentPermissionMode.Manual)]
    public void TryParse_AcceptsOnlyAutoAndManual(string value, bool ok, AgentPermissionMode expected) {
        AgentPermissionModeReader.TryParse(value, out var mode).Should().Be(ok);
        mode.Should().Be(expected);
    }
}
