using FluentAssertions;
using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Tests.Modules.HerdrSessions;

public class AgentTurnReaderTests {

    private static readonly string FinishedTurn = string.Join("\n", [
        "❯ Tarea anterior",
        "● Respuesta anterior",
        "❯ Crea el archivo hola.txt con el texto: hola",
        "  y confirma cuando esté listo.",
        "● Write(hola.txt)",
        "  ⎿  Wrote 1 line to hola.txt",
        "      1 hola",
        "● Read 2 files (ctrl+o to expand)",
        "● Listo, creé hola.txt.",
        "  Contiene una sola línea.",
        "",
        "✻ Cooked for 4s · done 0:06"
    ]);

    [Fact]
    public void ReadLastTurn_ReturnsActionsAndFinalReplyOfTheLastPrompt() {
        var turn = AgentTurnReader.ReadLastTurn(FinishedTurn, 3000);

        turn.Actions.Should().Equal("Write(hola.txt)", "Read 2 files (ctrl+o to expand)");
        turn.Reply.Should().Be("Listo, creé hola.txt.\nContiene una sola línea.");
    }

    [Fact]
    public void ReadLastTurn_TruncatesLongReplies() {
        var turn = AgentTurnReader.ReadLastTurn("❯ hola\n● " + new string('x', 50), 10);

        turn.Reply.Should().Be(new string('x', 10) + "…");
    }

    [Fact]
    public void ReadLastTurn_WithoutReply_ReturnsNull() {
        AgentTurnReader.ReadLastTurn("❯ hola\n● Bash(ls)", 100).Reply.Should().BeNull();
    }

    [Fact]
    public void ReadPermissionPrompt_ParsesQuestionAndNumberedOptions() {
        var screen = string.Join("\n", [
            "● Bash(rm hola.txt)",
            "╭──────────────────────────────────────╮",
            "│ Bash command                         │",
            "│                                      │",
            "│   rm hola.txt                        │",
            "│ Do you want to proceed?              │",
            "│ ❯ 1. Yes                             │",
            "│   2. Yes, and don't ask again        │",
            "│   3. No, and tell Claude what to do  │",
            "╰──────────────────────────────────────╯"
        ]);

        var prompt = AgentTurnReader.ReadPermissionPrompt(screen);

        prompt.Should().NotBeNull();
        prompt!.Question.Should().Be("Bash command\nrm hola.txt\nDo you want to proceed?");
        prompt.Options.Select(o => (o.Key, o.Label)).Should().Equal(("1", "Yes"), ("2", "Yes, and don't ask again"), ("3", "No, and tell Claude what to do"));
    }

    [Fact]
    public void ReadPermissionPrompt_WithoutOptions_ReturnsNull() {
        AgentTurnReader.ReadPermissionPrompt("texto suelto\nsin opciones").Should().BeNull();
    }

    [Fact]
    public void PermissionSignature_IgnoresCursorPositionAndExtraSpaces() {
        var before = AgentTurnReader.ReadPermissionPrompt("Do you want to proceed?\n❯ 1. Yes\n  2. No");
        var after = AgentTurnReader.ReadPermissionPrompt("Do you  want to   proceed?\n  1. Yes\n❯ 2.  No");

        AgentTurnReader.PermissionSignature(after).Should().Be(AgentTurnReader.PermissionSignature(before)).And.NotBeEmpty();
    }

    [Fact]
    public void PermissionSignature_ChangesWithTheQuestionOrTheOptions() {
        var original = AgentTurnReader.PermissionSignature(AgentTurnReader.ReadPermissionPrompt("Delete a.txt?\n❯ 1. Yes\n  2. No"));

        AgentTurnReader.PermissionSignature(AgentTurnReader.ReadPermissionPrompt("Delete b.txt?\n❯ 1. Yes\n  2. No")).Should().NotBe(original);
        AgentTurnReader.PermissionSignature(AgentTurnReader.ReadPermissionPrompt("Delete a.txt?\n❯ 1. Yes\n  2. Yes, always\n  3. No")).Should().NotBe(original);
    }

    [Fact]
    public void PermissionSignature_WithoutPrompt_IsEmpty() {
        AgentTurnReader.PermissionSignature(null).Should().BeEmpty();
    }
}
