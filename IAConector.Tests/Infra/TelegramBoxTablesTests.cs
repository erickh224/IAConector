using AwesomeAssertions;
using IAConector.Infra.Telegram;

namespace IAConector.Tests.Infra;

public class TelegramBoxTablesTests {

    // Así dibuja Claude Code en la terminal una tabla de 2 columnas y 6 filas: celdas partidas en varias líneas
    // y un separador entre cada fila.
    private const string _realTable = """
        ┌──────────────────────┬──────────────────────────────┐
        │         Caso         │       Qué hace el bot        │
        ├──────────────────────┼──────────────────────────────┤
        │ Cierras una pestaña  │ Si falta 2 ciclos seguidos   │
        │                      │ (~1 min), cierra su tema     │
        ├──────────────────────┼──────────────────────────────┤
        │ La pestaña vuelve    │ Reabre el mismo tema         │
        │ con el mismo id      │                              │
        ├──────────────────────┼──────────────────────────────┤
        │ herdr falla o        │ No cuenta como ciclo, no     │
        │ devuelve la lista    │ cierra nada                  │
        │ vacía                │                              │
        ├──────────────────────┼──────────────────────────────┤
        │ Borras un tema con   │ Lo recrea una vez, con la    │
        │ la sesión viva       │ próxima actividad de la      │
        │                      │ sesión                       │
        ├──────────────────────┼──────────────────────────────┤
        │ Lo borras otra vez   │ La sesión queda sin tema ni  │
        │                      │ avisos hasta que se cierre   │
        ├──────────────────────┼──────────────────────────────┤
        │ Envío a un tema      │ Lo detecta, va al tema       │
        │ borrado              │ recreado y nunca cae al      │
        │                      │ privado                      │
        └──────────────────────┴──────────────────────────────┘
        """;

    private static readonly string _realTableAsMarkdown = """
        | Caso | Qué hace el bot |
        |---|---|
        | Cierras una pestaña | Si falta 2 ciclos seguidos (~1 min), cierra su tema |
        | La pestaña vuelve con el mismo id | Reabre el mismo tema |
        | herdr falla o devuelve la lista vacía | No cuenta como ciclo, no cierra nada |
        | Borras un tema con la sesión viva | Lo recrea una vez, con la próxima actividad de la sesión |
        | Lo borras otra vez | La sesión queda sin tema ni avisos hasta que se cierre |
        | Envío a un tema borrado | Lo detecta, va al tema recreado y nunca cae al privado |
        """.ReplaceLineEndings("\n");

    [Fact]
    public void Real_two_column_table_becomes_a_markdown_table_with_its_wrapped_cells_joined() {
        var markdown = TelegramBoxTables.ToMarkdown(_realTable, out var converted);

        converted.Should().BeTrue();
        markdown.Should().Be(_realTableAsMarkdown);
    }

    [Fact]
    public void Real_table_as_the_herdr_screen_reader_leaves_it_is_converted_the_same() {
        // El lector de pantalla quita el borde exterior de cada línea: line.Trim().Trim('│').TrimEnd().
        var read = string.Join('\n', _realTable.Split('\n').Select(line => line.Trim().Trim('│').TrimEnd()));

        TelegramBoxTables.ToMarkdown(read, out _).Should().Be(_realTableAsMarkdown);
    }

    [Fact]
    public void Finish_notice_keeps_its_text_and_shows_the_table_as_cards_on_the_phone() {
        var notice = $"✅ Hermes (#16) terminó\n\nQuedó así:\n{_realTable}\nListo para reiniciar.";

        var markdown = TelegramBoxTables.ToMarkdown(notice, out _);
        var html = TelegramMarkdown.ToHtml(markdown);

        markdown.Should().StartWith("✅ Hermes (#16) terminó\n\nQuedó así:\n\n| Caso | Qué hace el bot |").And.EndWith("privado |\n\nListo para reiniciar.");
        html.Should().Contain("<b>Cierras una pestaña</b>\n<i>Qué hace el bot:</i> Si falta 2 ciclos seguidos (~1 min), cierra su tema");
        html.Should().NotContainAny("┌", "│", "├", "└");
    }

    [Fact]
    public void Long_cells_become_a_list_with_the_first_column_in_bold() {
        var longText = new string('x', 85);
        var table = $"""
            ┌──────┬──────┐
            │ Caso │ Qué  │
            ├──────┼──────┤
            │ Uno  │ {longText} │
            ├──────┼──────┤
            │ Dos  │ corto │
            └──────┴──────┘
            """;

        TelegramBoxTables.ToMarkdown(table, out _).Should().Be($"- **Uno:** {longText}\n- **Dos:** corto");
    }

    [Fact]
    public void Tables_with_more_than_three_columns_become_a_list_that_names_the_extra_columns() {
        const string table = """
            ┌────┬──────┬───────┬──────┐
            │ PR │ Repo │ Estado│ Nota │
            ├────┼──────┼───────┼──────┤
            │ 83 │ back │ ok    │      │
            ├────┼──────┼───────┼──────┤
            │ 84 │ front│ falla │ CI   │
            └────┴──────┴───────┴──────┘
            """;

        TelegramBoxTables.ToMarkdown(table, out _).Should().Be("- **83:** back · _Estado:_ ok\n- **84:** front · _Estado:_ falla · _Nota:_ CI");
    }

    [Fact]
    public void Without_row_separators_a_line_with_an_empty_first_cell_continues_the_previous_row() {
        const string table = """
            ┌────────┬────────────┐
            │ Caso   │ Qué hace   │
            ├────────┼────────────┤
            │ Uno    │ primera    │
            │        │ parte      │
            │ Dos    │ otra       │
            └────────┴────────────┘
            """;

        TelegramBoxTables.ToMarkdown(table, out _).Should().Be("| Caso | Qué hace |\n|---|---|\n| Uno | primera parte |\n| Dos | otra |");
    }

    [Fact]
    public void Box_table_alone_inside_a_code_block_is_converted() {
        const string text = "Antes\n```\n┌───┬───┐\n│ a │ b │\n├───┼───┤\n│ 1 │ 2 │\n└───┴───┘\n```\nDespués";

        TelegramBoxTables.ToMarkdown(text, out _).Should().Be("Antes\n\n| a | b |\n|---|---|\n| 1 | 2 |\n\nDespués");
    }

    [Fact]
    public void Code_blocks_and_text_without_box_tables_are_left_alone() {
        const string text = "Texto con | pipes | y ─ guiones\n```\nvar x = 1; // ┌ no es tabla\n```\n| ya | es markdown |";

        TelegramBoxTables.ToMarkdown(text, out var converted).Should().BeSameAs(text);
        converted.Should().BeFalse();
    }

    [Fact]
    public void Single_column_boxes_like_the_prompt_input_are_not_tables() {
        const string text = "╭──────────────╮\n│ > escribe acá │\n╰──────────────╯";

        TelegramBoxTables.ToMarkdown(text, out var converted).Should().Be(text);
        converted.Should().BeFalse();
    }

    [Fact]
    public void Pipes_inside_cells_are_escaped_for_markdown() {
        const string table = "┌─────┬─────┐\n│ a   │ b   │\n├─────┼─────┤\n│ x   │ y|z │\n└─────┴─────┘";

        TelegramBoxTables.ToMarkdown(table, out _).Should().EndWith("| x | y\\|z |");
    }
}
