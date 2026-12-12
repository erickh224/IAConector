using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Tests.Modules.HerdrSessions;

public class AgentScreenTrimmerTests {

    private const string _rule = "──────────────────────────────";

    // Forma real de una pantalla de Claude Code en reposo: conversación, recap, caja de entrada entre
    // dos reglas y barra de estado debajo.
    private static readonly string _claudeScreen = string.Join("\n", [
        "  La nota llega vigente y entra por el camino normal.",
        "",
        "✻ Crunched for 37s · done 17:14",
        "",
        "※ recap: Estamos cerrando las pruebas BNPL con Toku en producción,",
        "  la cierras con el endpoint keep.",
        "                                        new task?",
        _rule,
        "❯ ",
        _rule,
        "  Opus 5.5  ·  contexto ░░░░ 0%",
        "  ⏵⏵ auto mode on (shift+tab to cycle)"
    ]);

    [Fact]
    public void StripChrome_RemovesInputBoxAndStatusBar() {
        var content = AgentScreenTrimmer.StripChrome(_claudeScreen);

        content.Should().EndWith("la cierras con el endpoint keep.");
        content.Should().NotContain("❯").And.NotContain("auto mode").And.NotContain("─").And.NotContain("new task?");
    }

    [Fact]
    public void StripChrome_WithoutRules_KeepsTextTrimmed() {
        AgentScreenTrimmer.StripChrome("hola\nmundo\n\n").Should().Be("hola\nmundo");
    }

    [Fact]
    public void StripChrome_KeepsRulesThatBelongToTheConversation() {
        var screen = string.Join("\n", ["tabla", _rule, "fila", _rule, "❯ ", _rule, "estado"]);

        AgentScreenTrimmer.StripChrome(screen).Should().Be($"tabla\n{_rule}\nfila");
    }

    [Fact]
    public void ExtractRecap_JoinsIndentedContinuationLines() {
        var recap = AgentScreenTrimmer.ExtractRecap(AgentScreenTrimmer.StripChrome(_claudeScreen));

        recap.Should().Be("Estamos cerrando las pruebas BNPL con Toku en producción, la cierras con el endpoint keep.");
    }

    [Fact]
    public void StripChrome_RemovesScrollOverlayAndIdleCompactionNotice() {
        var screen = string.Join("\n", [
            "  la orden lleg Jump to bottom (ctrl+End) ↓ den está reservada",
            "● Compacted while idle, before the prompt cache expired"
        ]);

        AgentScreenTrimmer.StripChrome(screen).Should().Be("  la orden lleg  den está reservada");
    }

    [Fact]
    public void StripChrome_RecognizesRulesCutMidCharacter() {
        var cutRule = _rule + (char)0xFFFD;
        var screen = string.Join("\n", ["respuesta", cutRule, "❯ ", cutRule, "estado"]);

        AgentScreenTrimmer.StripChrome(screen).Should().Be("respuesta");
    }

    [Fact]
    public void StripChrome_RecognizesRulesWithSessionLabelAndStatus() {
        var screen = string.Join("\n", ["respuesta", _rule + " Pestañas en herdr ─❯", _rule + " Opus 5.5 · 13%", "  ⏵⏵ auto mode on"]);

        AgentScreenTrimmer.StripChrome(screen).Should().Be("respuesta");
    }

    // Después de compactar, Claude Code lista los archivos releídos con la misma sangría que el recap.
    [Fact]
    public void ExtractRecap_StopsAtToolResultLines() {
        var screen = string.Join("\n", [
            "※ recap: Revisamos los tickets de soporte.",
            "  Lo siguiente es comentarlo en la daily.",
            "  ⎿  Read notas.md (49 lines)"
        ]);

        AgentScreenTrimmer.ExtractRecap(screen).Should().Be("Revisamos los tickets de soporte. Lo siguiente es comentarlo en la daily.");
    }

    [Fact]
    public void ExtractRecap_WithoutMarker_ReturnsNull() {
        AgentScreenTrimmer.ExtractRecap("sin resumen").Should().BeNull();
    }

    [Fact]
    public void Tail_ReturnsLastNonEmptyLines() {
        AgentScreenTrimmer.Tail("a\n\nb\n  \nc\nd", 2).Should().Be("c\nd");
    }

    [Fact]
    public void Tail_SkipsToolResultLines() {
        AgentScreenTrimmer.Tail("respuesta final\n  ⎿  Read notas.md (49 lines)", 1).Should().Be("respuesta final");
    }
}
