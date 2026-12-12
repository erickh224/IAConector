using System.Text;
using AwesomeAssertions;
using IAConector.Application.Modules.HerdrSessions;

namespace IAConector.Tests.Modules.HerdrSessions;

public sealed class ClaudeTranscriptTests : IDisposable {

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"iac-transcript-{Guid.NewGuid():N}");
    private readonly string _file;

    public ClaudeTranscriptTests() {
        Directory.CreateDirectory(Path.Combine(_root, "C--repo"));
        _file = Path.Combine(_root, "C--repo", "sess-1.jsonl");
        File.WriteAllText(_file, string.Empty);
    }

    public void Dispose() {
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Finds_the_transcript_of_a_session_in_any_project() {
        ClaudeTranscript.FindPath(_root, "sess-1").Should().Be(_file);
        ClaudeTranscript.FindPath(_root, "otra").Should().BeNull();
        ClaudeTranscript.FindPath(_root, "../sess-1").Should().BeNull();
    }

    [Fact]
    public void Answer_is_the_text_after_the_last_tool_with_steps_edits_and_time() {
        Append(
            User("arregla el login", "2026-12-10T10:00:00Z"),
            Assistant("2026-12-10T10:00:05Z", Text("Voy a revisarlo."), Tool("t1", "Read", """{"file_path":"C:\\repo\\Login.cs"}""")),
            Result("t1", "2026-12-10T10:00:06Z"),
            Assistant("2026-12-10T10:01:00Z", Tool("t2", "Edit", """{"file_path":"C:\\repo\\Login.cs"}""")),
            Result("t2", "2026-12-10T10:01:01Z"),
            Assistant("2026-12-10T10:03:10Z", Text("Listo: el login valida la clave.")));

        var turn = ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Should().ContainSingle().Subject;

        turn.Prompt.Should().Be("arregla el login");
        turn.Answer.Should().Be("Listo: el login valida la clave.");
        turn.Steps.Should().Be(2);
        turn.Edited.Should().Equal("Login.cs");
        turn.Open.Should().BeFalse();
        ClaudeTranscript.Footer(turn).Should().Be("⏱ 3 min · 2 pasos · ✏️ Login.cs");
    }

    [Fact]
    public void Reads_only_what_came_after_the_mark() {
        Append(User("primero"), Assistant(null, Text("uno")));
        var mark = ClaudeTranscript.Size(_file);
        Append(User("segundo"), Assistant(null, Text("dos")));

        var read = ClaudeTranscript.ReadTurnsAfter(_file, mark);

        read.Turns.Should().ContainSingle().Which.Answer.Should().Be("dos");
        read.End.Should().Be(ClaudeTranscript.Size(_file));
    }

    [Fact]
    public void A_half_written_last_line_waits_for_the_next_read() {
        Append(User("hola"));
        var complete = ClaudeTranscript.Size(_file);
        File.AppendAllText(_file, """{"type":"assistant","message":{"content":[{"type":"te""", Encoding.UTF8);

        var read = ClaudeTranscript.ReadTurnsAfter(_file, 0);

        read.End.Should().Be(complete);
        read.Turns.Single().Answer.Should().BeEmpty();
    }

    [Fact]
    public void A_tool_without_result_leaves_the_turn_open_with_its_lead() {
        Append(
            User("borra la carpeta tmp"),
            Assistant(null, Tool("t1", "Bash", """{"command":"ls"}""")),
            Result("t1"),
            Assistant(null, Text("Necesito permiso para borrar."), Tool("t2", "Bash", """{"command":"rm -rf tmp"}""")));

        var turn = ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Single();

        turn.Open.Should().BeTrue();
        turn.Lead.Should().Be("Necesito permiso para borrar.");
        turn.Answer.Should().Be("Necesito permiso para borrar.");
    }

    [Fact]
    public void Wrappers_meta_sidechains_and_interruptions_are_not_prompts() {
        Append(
            User("<command-name>/clear</command-name>"),
            """{"type":"user","isMeta":true,"message":{"content":"Caveat"}}""",
            """{"type":"user","isSidechain":true,"message":{"content":"tarea del subagente"}}""",
            """{"type":"user","message":{"content":[{"type":"text","text":"[Request interrupted by user]"}]}}""",
            User("de verdad"),
            """{"type":"assistant","isSidechain":true,"message":{"content":[{"type":"text","text":"subagente"}]}}""",
            Assistant(null, Text("respuesta")));

        var turns = ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns;

        turns.Should().ContainSingle();
        turns[0].Prompt.Should().Be("de verdad");
        turns[0].Answer.Should().Be("respuesta");
    }

    [Theory]
    [InlineData("<command-name>/model</command-name>\n<command-message>model</command-message>\n<command-args>haiku</command-args>")]
    [InlineData("<local-command-stdout>Set model to haiku</local-command-stdout>")]
    [InlineData("<local-command-stderr>error</local-command-stderr>")]
    [InlineData("<bash-input>ls</bash-input>")]
    [InlineData("<bash-stdout>a.txt</bash-stdout><bash-stderr></bash-stderr>")]
    [InlineData("<system-reminder>\nrecordatorio\n</system-reminder>")]
    [InlineData("<task-notification>\n<task-id>t1</task-id>\n<status>completed</status>\n</task-notification>")]
    [InlineData("<artifact-content-authored-by-others/>\nThis session is being continued from a previous conversation that ran out of context.")]
    [InlineData("<artifact-content-authored-by-others />\nresumen")]
    [InlineData("This session is being continued from a previous conversation that ran out of context. Summary:\n1. algo")]
    [InlineData("[Request interrupted by user for tool use]")]
    public void Harness_messages_are_not_prompts_even_without_flags(string content) {
        Append(User(content), Assistant(null, Text("respuesta")));

        ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Single().Prompt.Should().BeNull();
    }

    [Fact]
    public void A_harness_text_block_beside_an_image_is_not_a_prompt() {
        Append("""{"type":"user","message":{"content":[{"type":"text","text":"<artifact-content-authored-by-others/>\nresumen"},{"type":"image","source":{}}]}}""");

        ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Should().BeEmpty();
    }

    [Theory]
    [InlineData("<pasted_content id=\"1\">x</pasted_content>", "x")]
    [InlineData("<pasted_content id=\"e4\">\nlinea uno\nlinea dos\n</pasted_content id=\"e4\">", "linea uno\nlinea dos")]
    [InlineData("revisa esto:\n<pasted_content id=\"2a\">\nlog\n</pasted_content id=\"2a\">\n¿qué es?", "revisa esto:\nlog\n¿qué es?")]
    [InlineData("<pasted_content id=\"3\">\nuno\n</pasted_content id=\"3\">\n<pasted_content id=\"4\">\ndos\n</pasted_content id=\"4\">", "uno\ndos")]
    [InlineData("<pasted_content id=\"5\">\r\nwindows\r\n</pasted_content id=\"5\">", "windows")]
    public void Pasted_text_is_the_human_prompt_without_its_wrapper(string content, string prompt) {
        Append(User(content));

        ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Single().Prompt.Should().Be(prompt);
    }

    [Fact]
    public void An_empty_paste_is_not_a_prompt() {
        Append(User("<pasted_content id=\"6\">\n</pasted_content id=\"6\">"), Assistant(null, Text("respuesta")));

        ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Single().Prompt.Should().BeNull();
    }

    [Fact]
    public void A_pasted_text_with_an_image_keeps_the_image_note() {
        Append("""{"type":"user","message":{"content":[{"type":"text","text":"<pasted_content id=\"7\">\nlog\n</pasted_content id=\"7\">"},{"type":"image","source":{}}]}}""");

        ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Single().Prompt.Should().Be("log [1 imagen]");
    }

    [Fact]
    public void A_continued_session_summary_does_not_split_the_turn() {
        Append(
            User("arregla el test"),
            Assistant(null, Tool("t1", "Bash", """{"command":"dotnet test"}""")),
            Result("t1"),
            User("This session is being continued from a previous conversation that ran out of context."),
            Assistant(null, Text("listo")));

        var turn = ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Single();

        turn.Prompt.Should().Be("arregla el test");
        turn.Answer.Should().Be("listo");
    }

    [Fact]
    public void Pasted_images_are_noted_in_the_prompt() {
        Append("""{"type":"user","message":{"content":[{"type":"text","text":"mira esto"},{"type":"image","source":{}}]}}""");

        ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Single().Prompt.Should().Be("mira esto [1 imagen]");
    }

    [Fact]
    public void Each_turn_knows_the_byte_where_it_starts() {
        Append(User("primero"), Assistant(null, Text("uno")));
        var second = ClaudeTranscript.Size(_file);
        Append(User("segundo"), Assistant(null, Text("dos")));

        var turns = ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns;

        turns.Select(t => t.Start).Should().Equal(0, second);
        ClaudeTranscript.ReadTurnsAfter(_file, second).Turns.Single().Start.Should().Be(second);
    }

    [Fact]
    public void A_limit_stops_the_read_at_that_byte() {
        Append(User("primero"), Assistant(null, Text("uno")));
        var limit = ClaudeTranscript.Size(_file);
        Append(User("segundo"), Assistant(null, Text("dos")));

        var read = ClaudeTranscript.ReadTurnsAfter(_file, 0, limit);

        read.Turns.Should().ContainSingle().Which.Answer.Should().Be("uno");
        read.End.Should().Be(limit);
    }

    [Fact]
    public void The_last_step_names_the_tool_and_the_file_it_edited() {
        Append(
            User("arregla"),
            Assistant(null, Tool("t1", "Bash", """{"command":"dotnet build"}""")),
            Result("t1"),
            Assistant(null, Tool("t2", "Edit", """{"file_path":"C:\\repo\\Login.cs"}""")));

        ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Single().LastStep.Should().Be("Edit Login.cs");
    }

    [Fact]
    public void The_last_step_of_a_command_shows_the_command() {
        Append(User("compila"), Assistant(null, Tool("t1", "Bash", """{"command":"dotnet build\n  --no-restore"}""")));

        ClaudeTranscript.ReadTurnsAfter(_file, 0).Turns.Single().LastStep.Should().Be("Bash dotnet build --no-restore");
    }

    [Fact]
    public void Each_turn_ends_where_the_next_one_starts_and_the_last_at_the_end_of_the_read() {
        Append(User("primero"), Assistant(null, Text("uno")), User("segundo"), Assistant(null, Text("dos")));

        var read = ClaudeTranscript.ReadTurnsAfter(_file, 0);

        read.Turns.Should().HaveCount(2);
        read.Turns[0].End.Should().Be(read.Turns[1].Start);
        read.Turns[1].End.Should().Be(read.End);
    }

    [Fact]
    public void Steps_of_a_turn_come_in_order_with_what_each_tool_touched() {
        Append(User("antes"), Assistant(null, Tool("t0", "Read", """{"file_path":"C:\\repo\\Viejo.cs"}""")));
        var from = ClaudeTranscript.Size(_file);
        Append(
            User("arregla el login"),
            Assistant(null, Text("Reviso."), Tool("t1", "Grep", """{"pattern":"Login\\(","path":"src"}""")),
            Result("t1"),
            Assistant(null, Tool("t2", "Read", """{"file_path":"C:\\repo\\Login.cs"}"""), Tool("t3", "Edit", """{"file_path":"/repo/src/Login.cs","old_string":"a"}""")),
            Result("t2"),
            Result("t3"),
            Assistant(null, Tool("t4", "Bash", """{"command":"dotnet test","description":"Corre los tests"}""")),
            Result("t4"),
            Assistant(null, Tool("t5", "mcp__linear__get_issue", """{"id":"PG-1"}"""), Tool("t6", "TodoWrite", """{"todos":[]}""")),
            Assistant(null, Text("Listo.")));
        var to = ClaudeTranscript.Size(_file);
        Append(User("después"), Assistant(null, Tool("t7", "Write", """{"file_path":"C:\\repo\\Nuevo.cs"}""")));

        var steps = ClaudeTranscript.ReadSteps(_file, from, to);

        steps.Select(s => s.Label()).Should().Equal(@"Grep Login\(", "Read Login.cs", "Edit Login.cs", "Bash dotnet test", "linear get_issue", "TodoWrite");
        steps.Select(s => s.Icon).Should().Equal("🔎", "📖", "✏️", "🖥️", "🔌", "📝");
    }

    [Fact]
    public void A_step_argument_is_one_line_without_control_characters_and_cut_short() {
        var command = "echo \u001b[31m hola\r\n\tmundo " + new string('y', 200);
        Append(User("x"), Assistant(null, Tool("t1", "Bash", "{\"command\":" + Json(command) + "}")));

        var step = ClaudeTranscript.ReadSteps(_file, 0, ClaudeTranscript.Size(_file)).Single();

        step.Argument.Should().StartWith("echo [31m hola mundo y").And.NotContainAny("\u001b", "\n", "\t");
        step.Label().Should().HaveLength("Bash ".Length + ClaudeToolStep.MaxArgumentChars).And.EndWith("…");
    }

    [Fact]
    public void Steps_of_an_empty_range_are_empty() {
        ClaudeTranscript.ReadSteps(_file, 0, 0).Should().BeEmpty();
    }

    [Fact]
    public void Footer_lists_up_to_three_files() {
        var turn = new ClaudeTranscriptTurn("p", "a", 1, ["a.cs", "b.cs", "c.cs", "d.cs", "e.cs"], null, null, false, string.Empty);

        ClaudeTranscript.Footer(turn).Should().Be("1 paso · ✏️ a.cs, b.cs, c.cs +2");
    }

    private void Append(params string[] lines) {
        File.AppendAllText(_file, string.Concat(lines.Select(l => l + "\n")), new UTF8Encoding(false));
    }

    private static string User(string text, string? at = null) {
        return "{\"type\":\"user\"," + Stamp(at) + "\"message\":{\"role\":\"user\",\"content\":" + Json(text) + "}}";
    }

    private static string Assistant(string? at, params string[] blocks) {
        return "{\"type\":\"assistant\"," + Stamp(at) + "\"message\":{\"role\":\"assistant\",\"content\":[" + string.Join(",", blocks) + "]}}";
    }

    private static string Result(string toolId, string? at = null) {
        return "{\"type\":\"user\"," + Stamp(at) + "\"message\":{\"role\":\"user\",\"content\":[{\"type\":\"tool_result\",\"tool_use_id\":\"" + toolId + "\",\"content\":\"ok\"}]}}";
    }

    private static string Text(string text) {
        return $$"""{"type":"text","text":{{Json(text)}}}""";
    }

    private static string Tool(string id, string name, string input) {
        return $$"""{"type":"tool_use","id":"{{id}}","name":"{{name}}","input":{{input}}}""";
    }

    private static string Stamp(string? at) {
        return at == null ? string.Empty : $"\"timestamp\":\"{at}\",";
    }

    private static string Json(string text) {
        return System.Text.Json.JsonSerializer.Serialize(text);
    }
}
