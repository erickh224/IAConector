namespace IAConector.Tests.Modules.HerdrSessions;

/// <summary>
/// Pantallas reales de AskUserQuestion en Claude Code 2.1.346, leídas con «herdr agent read --source visible --lines 40
/// --format text» mientras se respondían con las teclas que manda el coordinador.
/// </summary>
internal static class AgentAskRealScreens {

    public const string SingleQuestion = """
        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask · Color

          Which color do you prefer?
          ❯ 1. Red
               Warm color
            2. Green
               Calm color
            3. Blue
               Cool color
            4. Type something else

          ↑/↓ to navigate · enter to select · esc to cancel
        """;

    public const string SingleTypedInField = """
        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask · Color

          Which color do you prefer?
            1. Red
               Warm color
            2. Green
               Calm color
            3. Blue
               Cool color
          ❯ 4. Purple

          ↑/↓ to navigate · enter to submit · ctrl+g to edit in Notepad · esc to cancel
        """;

    public const string SingleAfterLeavingField = """
        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask · Color

          Which color do you prefer?
            1. Red
               Warm color
            2. Green
               Calm color
          ❯ 3. Blue
               Cool color
            4. Purple

          ↑/↓ to navigate · enter to select · esc to cancel
        """;

    public const string MultiSelect = """
        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask · Fruits

          Which fruits do you want?
          ❯ 1. [ ] Apple
                   Red fruit
            2. [ ] Pear
                   Green fruit
            3. [ ] Grape
                   Small fruit
            4. [ ] Type something else
               Submit

          ↑/↓ to navigate · space to toggle · esc to cancel
        """;

    public const string MultiTypedInField = """
        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask · Fruits

          Which fruits do you want?
            1. [ ] Apple
                   Red fruit
            2. [ ] Pear
                   Green fruit
            3. [✔] Grape
                   Small fruit
          ❯ 4. [✔] Kiwi
               Submit

          ↑/↓ to navigate · enter to confirm · ctrl+g to edit in Notepad · esc to cancel
        """;

    public const string MultiCursorOnSubmit = """
        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask · Fruits

          Which fruits do you want?
            1. [ ] Apple
                   Red fruit
            2. [ ] Pear
                   Green fruit
            3. [✔] Grape
                   Small fruit
            4. [✔] Kiwi2
          ❯    Submit

          ↑/↓ to navigate · enter to confirm · esc to cancel
        """;

    public const string FirstOfTwo = """
        ❯ Use the AskUserQuestion tool now with exactly two questions in one call. Q1: header 'Size', question 'Which size?', single-select, options Small (Little one), Large (Big one). Q2:
          header 'Toppings', question 'Which toppings?', multiSelect true, options Cheese (Melted), Ham (Sliced), Corn (Sweet). Do nothing else.











        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask  Size   Toppings   Submit

          Which size?
          ❯ 1. Small
               Little one
            2. Large
               Big one
            3. Type something else

          ↑/↓ to navigate · ←/→ to switch · enter to select · esc to cancel
        """;

    public const string SecondOfTwoMulti = """
        ❯ Use the AskUserQuestion tool now with exactly two questions in one call. Q1: header 'Size', question 'Which size?', single-select, options Small (Little one), Large (Big one). Q2:
          header 'Toppings', question 'Which toppings?', multiSelect true, options Cheese (Melted), Ham (Sliced), Corn (Sweet). Do nothing else.








        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask  Size ✔   Toppings   Submit

          Which toppings?
          ❯ 1. [ ] Cheese
                   Melted
            2. [ ] Ham
                   Sliced
            3. [ ] Corn
                   Sweet
            4. [ ] Type something else
               Next

          ↑/↓ to navigate · ←/→ to switch · space to toggle · esc to cancel
        """;

    public const string SecondOfTwoOnNext = """
        ❯ Use the AskUserQuestion tool now with exactly two questions in one call. Q1: header 'Size', question 'Which size?', single-select, options Small (Little one), Large (Big one). Q2:
          header 'Toppings', question 'Which toppings?', multiSelect true, options Cheese (Melted), Ham (Sliced), Corn (Sweet). Do nothing else.








        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask  Size ✔   Toppings ✔   Submit

          Which toppings?
            1. [✔] Cheese
                   Melted
            2. [ ] Ham
                   Sliced
            3. [✔] Corn
                   Sweet
            4. [ ] Type something else
          ❯    Next

          ↑/↓ to navigate · enter to confirm · esc to cancel
        """;

    public const string Review = """
        ❯ Use the AskUserQuestion tool now with exactly two questions in one call. Q1: header 'Size', question 'Which size?', single-select, options Small (Little one), Large (Big one). Q2:
          header 'Toppings', question 'Which toppings?', multiSelect true, options Cheese (Melted), Ham (Sliced), Corn (Sweet). Do nothing else.








        ──────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────────
          Ask  Size ✔   Toppings ✔   Submit

          Size:      Large
          Toppings:  Cheese, Corn

          ❯ 1. Submit answers
            2. Cancel

          ↑/↓ to navigate · ←/→ to switch · enter to select · esc to cancel
        """;

    /// <summary>Pone el cursor (❯) en la fila que empieza con <paramref name="row"/> («2.», «Submit», «Next»), como al moverlo con las flechas.</summary>
    public static string WithCursorOn(string screen, string row) {
        var lines = screen.Split('\n').Select(line => line.StartsWith("  ❯ ", StringComparison.Ordinal) ? "    " + line[4..] : line).ToList();
        var target = lines.FindIndex(line => line.StartsWith("    ", StringComparison.Ordinal) && line.TrimStart().StartsWith(row, StringComparison.Ordinal));
        lines[target] = string.Concat(lines[target].AsSpan(0, 2), "❯", lines[target].AsSpan(3));
        return string.Join('\n', lines);
    }
}
