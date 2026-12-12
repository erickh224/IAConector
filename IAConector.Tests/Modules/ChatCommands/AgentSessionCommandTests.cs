using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Persistence;
using IAConector.Application.Modules.ChatAssistant;
using IAConector.Application.Modules.ChatAssistant.Scopes;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Options;
using IAConector.Domain.Services.Security;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Modules.ChatCommands;

public class AgentSessionCommandTests : IDisposable {

    private const string _conversation = "-1009876543210:45";
    private const string _permissionScreen = "Bash command\n  rm hola.txt\nDo you want to proceed?\n❯ 1. Yes\n  2. Yes, and don't ask again\n  3. No, and tell Claude what to do differently (esc)";

    private readonly Mock<IHerdrSessionManager> _sessions = new();
    private readonly Mock<IHerdrClient> _herdr = new();
    private readonly Mock<ICurrentChatUser> _user = new();
    private readonly TopicScreenSettings _screenSettings = new();
    private readonly List<IReadOnlyList<string>> _sentKeys = [];
    private readonly Mock<IHerdrDelegationCoordinator> _coordinator = new();
    private readonly ChatCommandButtons _buttons = new();
    private readonly InMemorySessionTopicMap _topics = new();
    private TelegramForumOptions _forum = new() { Mode = TelegramMode.Forum, ForumChatId = "-1009876543210" };
    private readonly List<HerdrDelegationSnapshot> _active = [];
    private readonly string _claudeHome = Path.Combine(Path.GetTempPath(), $"iac-commands-{Guid.NewGuid():N}");
    private string Projects => Path.Combine(_claudeHome, "projects");

    public AgentSessionCommandTests() {
        _user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns(true);
        _herdr.Setup(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .Callback<string, IReadOnlyList<string>, CancellationToken>((_, keys, _) => _sentKeys.Add(keys))
            .Returns(Task.CompletedTask);
        _coordinator.Setup(x => x.ListActive()).Returns(() => _active);
    }

    [Fact]
    public async Task Si_in_a_topic_rereads_the_screen_and_presses_the_yes_option() {
        Live(Session(status: "blocked"));
        Screen(_permissionScreen);

        var reply = await Run(BotCommandCatalog.Si, "", Topic());

        _herdr.Verify(x => x.ReadAsync("w3:p1", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>()), Times.Once);
        _sentKeys.Should().ContainSingle().Which.Should().Equal("1");
        reply.Should().Contain("1. Yes").And.Contain("Soportes");
    }

    [Fact]
    public async Task No_presses_the_option_that_says_no_even_when_it_is_not_the_second() {
        Live(Session(status: "blocked"));
        Screen(_permissionScreen);

        await Run(BotCommandCatalog.No, "", Topic());

        _sentKeys.Should().ContainSingle().Which.Should().Equal("3");
    }

    [Fact]
    public async Task Yes_and_no_fall_back_to_the_first_and_last_option() {
        Live(Session(status: "blocked"));
        Screen("¿Qué base uso?\n❯ 1. Postgres\n  2. SQLite\n  3. Ninguna");

        await Run(BotCommandCatalog.Si, "", Topic());
        await Run(BotCommandCatalog.No, "", Topic());

        _sentKeys.Select(k => k.Single()).Should().Equal("1", "3");
    }

    [Fact]
    public async Task Yes_and_no_do_not_answer_a_question_from_the_agent() {
        Live(Session(status: "blocked"));
        Screen(HerdrSessions.AgentAskScreens.Review);

        var yes = await Run(BotCommandCatalog.Si, "", Topic());
        var no = await Run(BotCommandCatalog.No, "", Topic());

        _sentKeys.Should().BeEmpty();
        yes.Should().Contain("te está haciendo una pregunta").And.Be(no);
    }

    [Fact]
    public async Task Si_on_the_plan_dialog_approves_without_switching_to_auto_accept() {
        Live(Session(status: "blocked"));
        Screen("Would you like to proceed?\n❯ 1. Yes, and auto-accept edits\n  2. Yes, and manually approve edits\n  3. No, keep planning");

        var reply = await Run(BotCommandCatalog.Si, "", Topic());

        _sentKeys.Should().ContainSingle().Which.Should().Equal("2");
        reply.Should().Contain("manually approve");
    }

    [Theory]
    [InlineData("Do you want to proceed?\n❯ 1. Yes, and bypass permissions\n  2. Yes, and don't ask again\n  3. No")]
    [InlineData("Allow edits?\n❯ 1. Yes, allow all edits during this session\n  2. Cancelar")]
    public async Task Si_sends_nothing_when_every_yes_widens_the_permissions(string screen) {
        Live(Session(status: "blocked"));
        Screen(screen);

        var reply = await Run(BotCommandCatalog.Si, "", Topic());

        _sentKeys.Should().BeEmpty();
        reply.Should().Contain("amplía los permisos").And.Contain("/k");
    }

    [Fact]
    public async Task Si_is_refused_when_the_session_is_not_waiting_for_an_answer() {
        Live(Session(status: "working"));

        var reply = await Run(BotCommandCatalog.Si, "", Topic());

        reply.Should().Contain("no está esperando");
        _herdr.Verify(x => x.SendKeysAsync(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Si_without_a_recognizable_dialog_sends_nothing() {
        Live(Session(status: "blocked"));
        Screen("algo raro en pantalla");

        var reply = await Run(BotCommandCatalog.Si, "", Topic());

        reply.Should().Contain("/pantalla");
        _sentKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Parar_sends_escape_to_the_pane_of_the_topic_session() {
        Live(Session());

        var reply = await Run(BotCommandCatalog.Parar, "", Topic());

        _herdr.Verify(x => x.SendKeysAsync("w3:p1", It.Is<IReadOnlyList<string>>(k => k.SequenceEqual(new[] { "esc" })), It.IsAny<CancellationToken>()), Times.Once);
        reply.Should().Contain("Esc");
    }

    [Fact]
    public async Task K_sends_only_allowed_keys() {
        Live(Session());

        await Run(BotCommandCatalog.Teclas, "down Enter", Topic());
        var rejected = await Run(BotCommandCatalog.Teclas, "enter ctrl+z", Topic());

        _sentKeys.Should().ContainSingle().Which.Should().Equal("down", "enter");
        rejected.Should().Contain("ctrl+z");
    }

    [Fact]
    public async Task K_without_keys_explains_how_to_use_it() {
        Live(Session());

        var reply = await Run(BotCommandCatalog.Teclas, "", Topic());

        reply.Should().StartWith("Uso: /k");
        _sentKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task In_general_the_first_argument_picks_the_session() {
        _sessions.Setup(x => x.FindAsync("4", It.IsAny<CancellationToken>())).ReturnsAsync(Session());

        await Run(BotCommandCatalog.Teclas, "#4 esc", topic: null);

        _sentKeys.Should().ContainSingle().Which.Should().Equal("esc");
    }

    [Fact]
    public async Task In_general_without_a_number_it_asks_for_one() {
        var reply = await Run(BotCommandCatalog.Parar, "", topic: null);

        reply.Should().StartWith("Uso: /parar <número>");
        _sessions.Verify(x => x.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task A_read_only_session_is_not_written() {
        Live(Session(writable: false));

        var reply = await Run(BotCommandCatalog.Parar, "", Topic());

        reply.Should().Contain("solo lectura");
        _sentKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task A_closed_topic_acts_on_no_session() {
        var reply = await Run(BotCommandCatalog.Parar, "", new SessionConversationScope("w3:p1", "term_a", "Soportes", 4, closed: true));

        reply.Should().Contain("cerrada");
        _sessions.Verify(x => x.FindAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Only_the_owner_can_use_them() {
        _user.Setup(x => x.IsAtLeast(It.IsAny<string>())).Returns(false);
        Live(Session());

        var reply = await Run(BotCommandCatalog.Parar, "", Topic());

        reply.Should().Contain("owner");
        _sentKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Pantalla_shows_as_many_lines_as_the_topic_monitor_says() {
        Live(Session());
        _sessions.Setup(x => x.ReadAsync("term_a", It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, int? lines, CancellationToken _) => new HerdrSessionReading(Session(), lines ?? 0, "línea final", false));

        var monitor = await Run(BotCommandCatalog.Monitor, "80", Topic());
        var screen = await Run(BotCommandCatalog.Pantalla, "", Topic());

        monitor.Should().Contain("80");
        screen.Should().Contain("últimas 80 líneas").And.Contain("línea final");
    }

    [Theory]
    [InlineData("5")]
    [InlineData("500")]
    [InlineData("mucho")]
    public async Task Monitor_only_accepts_between_10_and_200_lines(string value) {
        var reply = await Run(BotCommandCatalog.Monitor, value, Topic());

        reply.Should().Contain("entre 10 y 200");
        _screenSettings.LinesFor(_conversation).Should().BeNull();
    }

    [Theory]
    [InlineData("avance off", false)]
    [InlineData("AVANCE no", false)]
    [InlineData("off", false)]
    [InlineData("avance on", true)]
    [InlineData("sí", true)]
    public async Task Monitor_turns_the_topic_progress_on_or_off(string arguments, bool expected) {
        _screenSettings.SetProgress(_conversation, !expected);

        var reply = await Run(BotCommandCatalog.Monitor, arguments, Topic());

        _screenSettings.ProgressOn(_conversation).Should().Be(expected);
        reply.Should().StartWith("Listo");
    }

    [Theory]
    [InlineData("avance")]
    [InlineData("avance quizás")]
    [InlineData("avance on 80")]
    public async Task Monitor_explains_how_to_switch_the_progress_when_the_value_is_unclear(string arguments) {
        var reply = await Run(BotCommandCatalog.Monitor, arguments, Topic());

        reply.Should().Be("Usa /monitor avance on o /monitor avance off.");
        _screenSettings.ProgressOn(_conversation).Should().BeTrue();
    }

    [Fact]
    public async Task Monitor_without_arguments_shows_the_lines_and_the_progress_of_the_topic() {
        await Run(BotCommandCatalog.Monitor, "60", Topic());
        var on = await Run(BotCommandCatalog.Monitor, "", Topic());
        await Run(BotCommandCatalog.Monitor, "avance off", Topic());
        var off = await Run(BotCommandCatalog.Monitor, "", Topic());

        on.Should().Contain("muestran 60 líneas").And.Contain("Avance mientras la sesión trabaja: prendido").And.Contain("/monitor avance on|off");
        off.Should().Contain("Avance mientras la sesión trabaja: apagado");
    }

    [Fact]
    public async Task Ultimo_sends_the_last_finished_answer_whole_with_its_footer() {
        var longAnswer = string.Concat(Enumerable.Repeat("bloque de respuesta larga. ", 400));
        Live(Session(writable: false, agentSessionId: "ses-1"));
        Transcript("ses-1",
            UserLine("primera", "2026-12-10T10:00:00Z"),
            AnswerLine("vieja", "2026-12-10T10:00:05Z"),
            UserLine("segunda", "2026-12-10T11:00:00Z"),
            AnswerLine(longAnswer, "2026-12-10T11:00:42Z"),
            UserLine("tercera, en curso", "2026-12-10T12:00:00Z"),
            ToolLine());

        var reply = await Run(BotCommandCatalog.Ultimo, "", Topic());

        reply.Should().StartWith(longAnswer.Trim()).And.EndWith("⏱ 42 s").And.NotContain("vieja");
    }

    [Fact]
    public async Task Ultimo_in_general_says_whose_answer_it_is() {
        _sessions.Setup(x => x.FindAsync("4", It.IsAny<CancellationToken>())).ReturnsAsync(Session(agentSessionId: "ses-2"));
        Transcript("ses-2", UserLine("hola", "2026-12-10T10:00:00Z"), AnswerLine("Hola, ¿qué hago?", "2026-12-10T10:00:03Z"));

        var reply = await Run(BotCommandCatalog.Ultimo, "4", topic: null);

        reply.Should().StartWith("🔁 Última respuesta de «Soportes»").And.Contain("Hola, ¿qué hago?");
    }

    [Fact]
    public async Task Ultimo_without_a_transcript_shows_the_screen() {
        Live(Session());
        _sessions.Setup(x => x.ReadAsync("term_a", It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HerdrSessionReading(Session(), 50, "lo que hay en pantalla", false));

        var reply = await Run(BotCommandCatalog.Ultimo, "", Topic());

        reply.Should().Contain("te muestro la pantalla").And.Contain("lo que hay en pantalla");
    }

    [Fact]
    public async Task Limpiar_asks_first_and_clears_only_when_confirmed() {
        Live(Session());
        var sut = CreateSut();

        var asked = await sut.ExecuteAsync(BotCommandCatalog.Limpiar, "", Message("/limpiar"), Topic());
        _herdr.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        var buttons = asked.Keyboard!.Single();
        buttons.Select(b => b.Text).Should().Equal("Sí, limpiar", "Cancelar");

        var outcome = await sut.HandleButtonAsync(Message("botón"), buttons[0].CallbackData);

        _herdr.Verify(x => x.PromptAsync("w3:p1", "/clear", It.IsAny<CancellationToken>()), Times.Once);
        outcome.ReplacementText.Should().Contain("Limpié");
        (await sut.HandleButtonAsync(Message("botón"), buttons[0].CallbackData)).Ack.Should().Contain("venció");
    }

    [Fact]
    public async Task Cancelar_leaves_the_session_alone() {
        Live(Session());
        var sut = CreateSut();
        var asked = await sut.ExecuteAsync(BotCommandCatalog.Limpiar, "", Message("/limpiar"), Topic());

        var outcome = await sut.HandleButtonAsync(Message("botón"), asked.Keyboard!.Single()[1].CallbackData);

        outcome.ReplacementText.Should().StartWith("Cancelado");
        _herdr.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Limpiar_confirmed_after_the_agent_started_working_does_not_clear() {
        Live(Session());
        var sut = CreateSut();
        var asked = await sut.ExecuteAsync(BotCommandCatalog.Limpiar, "", Message("/limpiar"), Topic());
        Live(Session(status: "working"));

        var outcome = await sut.HandleButtonAsync(Message("botón"), asked.Keyboard!.Single()[0].CallbackData);

        outcome.ReplacementText.Should().Contain("trabajando");
        _herdr.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("working", false)]
    [InlineData("blocked", false)]
    [InlineData("idle", true)]
    public async Task Limpiar_is_refused_while_the_session_is_busy(string status, bool withDelegation) {
        Live(Session(status: status));
        if(withDelegation) {
            _active.Add(new HerdrDelegationSnapshot("d1", 4, "Soportes", "w3:p1", "Sent", "algo", TimeSpan.FromMinutes(1), "term_a"));
        }

        var result = await CreateSut().ExecuteAsync(BotCommandCatalog.Limpiar, "", Message("/limpiar"), Topic());

        result.Keyboard.Should().BeNull();
        result.Reply.Should().Contain("No la limpio");
    }

    [Fact]
    public async Task A_button_only_works_for_who_asked_for_it() {
        Live(Session());
        var sut = CreateSut();
        var asked = await sut.ExecuteAsync(BotCommandCatalog.Limpiar, "", Message("/limpiar"), Topic());

        var outcome = await sut.HandleButtonAsync(Message("botón", userId: "2002"), asked.Keyboard!.Single()[0].CallbackData);

        outcome.Ack.Should().Contain("Solo quien pidió");
        _herdr.Verify(x => x.PromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Resumir_sends_compact_to_an_idle_session() {
        Live(Session());

        var reply = await Run(BotCommandCatalog.Resumir, "", Topic());

        _herdr.Verify(x => x.PromptAsync("w3:p1", "/compact", It.IsAny<CancellationToken>()), Times.Once);
        reply.Should().Contain("/compact");
    }

    [Fact]
    public async Task Skills_lists_user_project_and_plugin_skills_and_a_press_sends_it() {
        var project = Path.Combine(_claudeHome, "repo");
        SkillFile(Path.Combine(_claudeHome, "skills", "deploy"), "---\nname: deploy\ndescription: >\n  Publica la app\n  en dev\n---\n# Deploy");
        SkillFile(Path.Combine(_claudeHome, "skills", "interna"), "---\nname: interna\nuser-invocable: false\n---\n");
        SkillFile(Path.Combine(project, ".claude", "skills", "migrar"), "---\ndescription: Corre las migraciones\n---\n");
        var plugin = Path.Combine(_claudeHome, "plugin-cache", "revisor");
        SkillFile(Path.Combine(plugin, "skills", "pr"), "---\nname: pr\ndescription: Revisa el PR\n---\n");
        Directory.CreateDirectory(Path.Combine(_claudeHome, "plugins"));
        File.WriteAllText(Path.Combine(_claudeHome, "plugins", "installed_plugins.json"), System.Text.Json.JsonSerializer.Serialize(new { plugins = new Dictionary<string, object> { ["revisor@market"] = new[] { new { installPath = plugin } } } }));
        Live(Session(cwd: project));
        _sessions.Setup(x => x.IsAllowedDirectory(project)).Returns(true);
        _coordinator.Setup(x => x.DelegateDirectAsync("term_a", "/revisor:pr", It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HerdrDelegationTicket("d1", Session(), false, 0));
        var sut = CreateSut();

        var listed = await sut.ExecuteAsync(BotCommandCatalog.Skills, "", Message("/skills"), Topic());
        var buttons = listed.Keyboard!.SelectMany(r => r).ToList();
        var outcome = await sut.HandleButtonAsync(Message("botón"), buttons.Single(b => b.Text == "/revisor:pr").CallbackData);

        buttons.Select(b => b.Text).Should().Equal("/deploy", "/migrar", "/revisor:pr");
        listed.Keyboard!.First().Should().HaveCount(2);
        listed.Reply.Should().Contain("/deploy — Publica la app en dev");
        outcome.Ack.Should().Be("Mandé /revisor:pr.");
        _coordinator.Verify(x => x.DelegateDirectAsync("term_a", "/revisor:pr", It.Is<HerdrRequester>(r => r.ConversationId == _conversation && r.UserId == "1001"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Skills_of_a_folder_outside_the_allowed_root_are_not_read() {
        var project = Path.Combine(_claudeHome, "fuera");
        SkillFile(Path.Combine(project, ".claude", "skills", "secreta"), "---\nname: secreta\n---\n");
        SkillFile(Path.Combine(_claudeHome, "skills", "deploy"), "---\nname: deploy\n---\n");
        Live(Session(cwd: project));

        var listed = await CreateSut().ExecuteAsync(BotCommandCatalog.Skills, "", Message("/skills"), Topic());

        listed.Keyboard!.SelectMany(r => r).Select(b => b.Text).Should().Equal("/deploy");
    }

    [Fact]
    public async Task Many_skills_fit_in_one_short_message_with_a_page_of_buttons_and_the_filter_hint() {
        for(var i = 0; i < 60; i++) {
            SkillFile(Path.Combine(_claudeHome, "skills", $"skill-{i:00}"), $"---\nname: skill-{i:00}\ndescription: {new string('x', 300)}\n---\n");
        }

        Live(Session());

        var listed = await CreateSut().ExecuteAsync(BotCommandCatalog.Skills, "", Message("/skills"), Topic());

        listed.Keyboard!.SelectMany(r => r).Should().HaveCount(20);
        listed.Reply!.Length.Should().BeLessThan(3000);
        listed.Reply.Should().Contain("(60)").And.Contain("/skills <texto>");
    }

    [Fact]
    public async Task Skills_filter_by_name_or_description() {
        SkillFile(Path.Combine(_claudeHome, "skills", "deploy"), "---\nname: deploy\ndescription: Publica la app\n---\n");
        SkillFile(Path.Combine(_claudeHome, "skills", "tests"), "---\nname: tests\ndescription: Corre la suite\n---\n");
        Live(Session());

        var listed = await CreateSut().ExecuteAsync(BotCommandCatalog.Skills, "suite", Message("/skills suite"), Topic());

        listed.Keyboard!.SelectMany(r => r).Select(b => b.Text).Should().Equal("/tests");
    }

    [Fact]
    public async Task Agentes_puts_waiting_sessions_first_with_a_button_to_each_topic() {
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([
            Numbered(1, "Quieta", "idle", "term_1"),
            Numbered(2, "Trabaja", "working", "term_2"),
            Numbered(3, "Espera", "blocked", "term_3"),
            Numbered(4, "Sin tema", "done", "term_4")
        ]);
        await _topics.SaveAsync("Telegram", _forum.ForumChatId, new SessionTopicLink("w1:p1", 11, "Quieta", SessionTopicState.Open, TerminalId: "term_1"));
        await _topics.SaveAsync("Telegram", _forum.ForumChatId, new SessionTopicLink("w1:p2", 12, "Trabaja", SessionTopicState.Open, TerminalId: "term_2"));
        await _topics.SaveAsync("Telegram", _forum.ForumChatId, new SessionTopicLink("w1:p3", 13, "Espera", SessionTopicState.Open, TerminalId: "term_3"));

        var result = await CreateSut().ExecuteAsync(BotCommandCatalog.Agentes, "", Message("/agentes"), topic: null);

        result.Keyboard!.Select(r => r.Single().Text).Should().Equal("❗ #3 Espera", "⚡ #2 Trabaja", "💬 #1 Quieta");
        result.Keyboard![0].Single().Url.Should().Be("https://t.me/c/9876543210/13");
        result.Reply!.Split('\n').Skip(1).Should().Equal("❗ #3 Espera", "⚡ #2 Trabaja", "✅ #4 Sin tema · sin tema", "💬 #1 Quieta");
    }

    [Fact]
    public async Task Agentes_without_a_forum_is_a_plain_list() {
        _forum = new TelegramForumOptions();
        _sessions.Setup(x => x.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([Numbered(1, "Quieta", "idle", "term_1")]);

        var result = await CreateSut().ExecuteAsync(BotCommandCatalog.Agentes, "", Message("/agentes"), topic: null);

        result.Keyboard.Should().BeNull();
        result.Reply.Should().Contain("#1 Quieta");
    }

    private static HerdrSession Numbered(int number, string name, string status, string terminal) {
        return new HerdrSession(number, new HerdrAgent($"w1:p{number}", "w1", $"w1:t{number}", "claude", status, "Claude Code", @"C:\src", false, TerminalId: terminal), name, true);
    }

    private static void SkillFile(string folder, string content) {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "SKILL.md"), content);
    }

    public void Dispose() {
        if(Directory.Exists(_claudeHome)) {
            Directory.Delete(_claudeHome, recursive: true);
        }
    }

    private void Transcript(string sessionId, params string[] lines) {
        var project = Directory.CreateDirectory(Path.Combine(Projects, "C--src"));
        File.WriteAllLines(Path.Combine(project.FullName, $"{sessionId}.jsonl"), lines);
    }

    private static string UserLine(string text, string at) {
        return System.Text.Json.JsonSerializer.Serialize(new { type = "user", timestamp = at, message = new { content = text } });
    }

    private static string AnswerLine(string text, string at) {
        return System.Text.Json.JsonSerializer.Serialize(new { type = "assistant", timestamp = at, message = new { content = new[] { new { type = "text", text } } } });
    }

    private static string ToolLine() {
        return """{"type":"assistant","message":{"content":[{"type":"tool_use","id":"t9","name":"Bash","input":{}}]}}""";
    }

    private async Task<string> Run(string command, string arguments, SessionConversationScope? topic) {
        var result = await CreateSut().ExecuteAsync(command, arguments, Message("/" + command), topic);
        result.Handled.Should().BeTrue();
        return result.Reply!;
    }

    private void Live(HerdrSession session) {
        _sessions.Setup(x => x.FindAsync(session.Key, It.IsAny<CancellationToken>())).ReturnsAsync(session);
    }

    private void Screen(string text) {
        _herdr.Setup(x => x.ReadAsync("w3:p1", It.IsAny<int>(), HerdrReadSource.Visible, It.IsAny<CancellationToken>())).ReturnsAsync(text);
    }

    private AgentSessionCommandManager CreateSut() {
        return new AgentSessionCommandManager(
            _sessions.Object,
            _herdr.Object,
            _screenSettings,
            new ClaudeTranscriptLocator(Monitor()),
            _coordinator.Object,
            _buttons,
            new ClaudeSkillCatalog(Monitor()),
            _topics,
            new StaticOptions<TelegramForumOptions>(_forum),
            MsOptions.Create(new HerdrSessionsOptions { Enabled = true }),
            _user.Object,
            NullLogger<AgentSessionCommandManager>.Instance);
    }

    private StaticOptions<HerdrSessionsOptions> Monitor() {
        return new StaticOptions<HerdrSessionsOptions>(new HerdrSessionsOptions { ClaudeProjectsPath = Projects });
    }

    private static SessionConversationScope Topic() {
        return new SessionConversationScope("w3:p1", "term_a", "Soportes", 4);
    }

    private static HerdrSession Session(string status = "idle", bool writable = true, string? agentSessionId = null, string cwd = @"C:\src") {
        return new HerdrSession(4, new HerdrAgent("w3:p1", "w3", "w3:t1", "claude", status, "Claude Code", cwd, false, TerminalId: "term_a", AgentSessionId: agentSessionId), "Soportes", writable);
    }

    private static InboundChatMessage Message(string text, string userId = "1001") {
        return new InboundChatMessage {
            MessageId = "7",
            Channel = ChatChannel.Telegram,
            ConversationId = _conversation,
            ThreadId = 45,
            Sender = new ChatUser { Id = userId },
            Text = text
        };
    }
}
