namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>Pantallas de AskUserQuestion de Claude Code como las devuelve herdr (texto visible, sin colores).</summary>
internal static class AgentAskScreens {

    private const string _rule = "────────────────────────────────────────────────────────────────────────────────";

    public const string SingleQuestion = "● Voy a preparar el informe.\n"
        + "\n"
        + _rule + "\n"
        + " ☐ Formato\n"
        + "\n"
        + "¿En qué formato quieres el informe?\n"
        + "\n"
        + "❯ 1. PDF\n"
        + "     Listo para imprimir\n"
        + "  2. Markdown\n"
        + "     Fácil de editar\n"
        + "  3. Type something.\n"
        + _rule + "\n"
        + "  4. Chat about this\n"
        + "\n"
        + "Enter to select · ↑/↓ to navigate · Esc to cancel";

    public const string FirstOfTwo = "❯ Esto es una prueba de UI con 1. un paso y 2. otro\n"
        + _rule + "\n"
        + "←  ☐ Color  ☐ Frutas  ✔ Submit  →\n"
        + "\n"
        + "¿Qué color?\n"
        + "\n"
        + "❯ 1. Rojo\n"
        + "     Color rojo\n"
        + "  2. Verde\n"
        + "     Color verde\n"
        + "  3. Type something.\n"
        + _rule + "\n"
        + "  4. Chat about this\n"
        + "\n"
        + "Enter to select · Tab/Arrow keys to navigate · Esc to cancel";

    public const string SecondOfTwoMulti = _rule + "\n"
        + "←  ☒ Color  ☐ Frutas  ✔ Submit  →\n"
        + "\n"
        + "¿Qué frutas?\n"
        + "\n"
        + "❯ 1. [✔] Manzana\n"
        + "         Fruta manzana\n"
        + "  2. [ ] Pera\n"
        + "         Fruta pera\n"
        + "  3. [✔] Uva\n"
        + "  4. [ ] Type something\n"
        + "     Submit\n"
        + _rule + "\n"
        + "  5. Chat about this\n"
        + "\n"
        + "Enter to select · Tab/Arrow keys to navigate · Esc to cancel";

    public const string WithRealOther = _rule + "\n"
        + " ☐ Color\n"
        + "\n"
        + "¿Qué color?\n"
        + "\n"
        + "❯ 1. Rojo\n"
        + "  2. Verde\n"
        + "  3. Otro\n"
        + "     Uno que no esté en la lista\n"
        + "  4. Type something.\n"
        + _rule + "\n"
        + "  5. Chat about this\n"
        + "\n"
        + "Enter to select · ↑/↓ to navigate · Esc to cancel";

    public const string Review = _rule + "\n"
        + "←  ☒ Color  ☒ Frutas  ✔ Submit  →\n"
        + "\n"
        + "Review your answers\n"
        + "\n"
        + " ● ¿Qué color?\n"
        + "   → Verde\n"
        + " ● ¿Qué frutas?\n"
        + "   → Manzana, Uva\n"
        + "\n"
        + "Ready to submit your answers?\n"
        + "\n"
        + "❯ 1. Submit answers\n"
        + "  2. Cancel";

    public const string TodosOverPermission = "● Update Todos\n"
        + "  ⎿  ☒ Revisar el login\n"
        + "     ☐ Correr los tests\n"
        + "\n"
        + _rule + "\n"
        + " Bash command\n"
        + "   dotnet test\n"
        + " Do you want to proceed?\n"
        + " ❯ 1. Yes\n"
        + "   2. No\n"
        + " Esc to cancel";

    public static string MultiWithCursorOn(int option) {
        var screen = SecondOfTwoMulti.Replace("❯ 1. [✔] Manzana", "  1. [✔] Manzana", StringComparison.Ordinal);
        return option switch {
            0 => screen.Replace("     Submit", "❯    Submit", StringComparison.Ordinal),
            4 => screen.Replace("  4. [ ] Type something", "❯ 4. [ ] Type something", StringComparison.Ordinal),
            _ => screen.Replace($"  {option}. [", $"❯ {option}. [", StringComparison.Ordinal)
        };
    }

    public static string WithCursorOnOption(string screen, int option) {
        var lines = screen.Split('\n').Select(line => line.StartsWith("❯ ", StringComparison.Ordinal) && char.IsDigit(line[2]) ? "  " + line[2..] : line);
        return string.Join('\n', lines.Select(line => line.StartsWith($"  {option}. ", StringComparison.Ordinal) ? "❯ " + line[2..] : line));
    }
}
