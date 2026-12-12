using AwesomeAssertions;
using IAConector.Application.Modules.ChatCommands;

namespace IAConector.Tests.Modules.ChatCommands;

public class ChatCommandTextTests {

    [Theory]
    [InlineData("/limpiar", "limpiar", "")]
    [InlineData("/limpiar@mi_bot", "limpiar", "")]
    [InlineData("  /K@mi_bot down enter ", "k", "down enter")]
    [InlineData("/si 3", "si", "3")]
    public void Reads_the_command_without_the_bot_suffix(string text, string name, string arguments) {
        ChatCommandText.TryParse(text, out var parsedName, out var parsedArguments).Should().BeTrue();

        parsedName.Should().Be(name);
        parsedArguments.Should().Be(arguments);
    }

    [Theory]
    [InlineData("hola")]
    [InlineData("//help")]
    [InlineData("/")]
    [InlineData(null)]
    public void Text_that_is_not_a_command_is_not_parsed(string? text) {
        ChatCommandText.TryParse(text, out _, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData("//help", "/help")]
    [InlineData("//estado ahora", "/estado ahora")]
    [InlineData("/compact@mi_bot", "/compact")]
    [InlineData("/review@mi_bot el PR 12", "/review el PR 12")]
    [InlineData("corre los tests @juan", "corre los tests @juan")]
    [InlineData("/compact", "/compact")]
    public void The_agent_gets_one_slash_and_no_bot_suffix(string text, string expected) {
        ChatCommandText.ForAgent(text).Should().Be(expected);
    }

    [Theory]
    [InlineData("help", true, null)]
    [InlineData("start", true, null)]
    [InlineData("help", false, BotCommandCatalog.Ayuda)]
    [InlineData("mcp", true, null)]
    [InlineData("estado", true, null)]
    [InlineData("monitor", false, null)]
    [InlineData("monitor", true, BotCommandCatalog.Monitor)]
    [InlineData("sí", true, BotCommandCatalog.Si)]
    [InlineData("ayuda", true, BotCommandCatalog.Ayuda)]
    [InlineData("compact", true, null)]
    public void In_a_session_topic_only_the_topic_commands_belong_to_the_bot(string name, bool inTopic, string? expected) {
        (BotCommandCatalog.Find(name, inTopic)?.Name).Should().Be(expected);
    }

    [Fact]
    public void The_menu_uses_names_Telegram_accepts() {
        BotCommandCatalog.Menu(BotCommandPlace.Both).Should().OnlyContain(c => System.Text.RegularExpressions.Regex.IsMatch(c.Command, "^[a-z0-9_]{1,32}$") && c.Description.Length > 0 && c.Description.Length <= 256);
    }

    [Fact]
    public void The_private_menu_has_no_topic_only_commands_and_the_forum_menu_only_what_the_bot_answers_in_a_topic() {
        BotCommandCatalog.Menu(BotCommandPlace.General).Select(c => c.Command).Should().Contain(BotCommandCatalog.Mcp).And.NotContain(BotCommandCatalog.Monitor);
        var forum = BotCommandCatalog.ForumMenu().Select(c => c.Command).ToList();
        forum.Should().Contain([BotCommandCatalog.Monitor, BotCommandCatalog.Pantalla, BotCommandCatalog.Nuevo]).And.NotContain([BotCommandCatalog.Mcp, BotCommandCatalog.Estado, BotCommandCatalog.Agente]);
        forum.Should().OnlyContain(name => BotCommandCatalog.Find(name, true) != null);
    }

    [Fact]
    public void Help_lists_every_command_in_its_place() {
        ChatCommandHelp.Build(inSessionTopic: true).Should().Contain("/si").And.Contain("/monitor").And.Contain("//ayuda").And.NotContain("/mcp");
        ChatCommandHelp.Build(inSessionTopic: false).Should().Contain("/si <número>").And.Contain("/mcp").And.NotContain("/monitor");
    }

    [Fact]
    public void Access_admin_is_only_in_the_owner_menu_and_the_owner_help() {
        BotCommandCatalog.Menu(BotCommandPlace.General).Select(c => c.Command).Should().NotContain(BotCommandCatalog.Acceso);
        BotCommandCatalog.ForumMenu().Select(c => c.Command).Should().NotContain(BotCommandCatalog.Acceso);
        BotCommandCatalog.Menu(BotCommandPlace.General, forOwner: true).Select(c => c.Command).Should().Contain([BotCommandCatalog.Acceso, BotCommandCatalog.Mcp]);
        ChatCommandHelp.Build(inSessionTopic: false).Should().NotContain("/acceso");
        ChatCommandHelp.Build(inSessionTopic: false, isOwner: true).Should().Contain("/acceso [pendientes]");
        ChatCommandHelp.Build(inSessionTopic: true, isOwner: true).Should().NotContain("/acceso");
    }

    [Theory]
    [InlineData("down enter", new[] { "down", "enter" })]
    [InlineData("1", new[] { "1" })]
    [InlineData("Shift+Tab, ESCAPE", new[] { "shift+tab", "esc" })]
    [InlineData("ctrl+c space", new[] { "ctrl+c", "space" })]
    public void Keys_in_the_allow_list_are_normalized(string text, string[] expected) {
        AgentKeys.TryParse(text, out var keys, out var rejected).Should().BeTrue();

        keys.Should().Equal(expected);
        rejected.Should().BeNull();
    }

    [Theory]
    [InlineData("ctrl+z", "ctrl+z")]
    [InlineData("enter rm", "rm")]
    [InlineData("0", "0")]
    [InlineData("alt+f4", "alt+f4")]
    public void Any_other_key_is_rejected(string text, string expected) {
        AgentKeys.TryParse(text, out var keys, out var rejected).Should().BeFalse();

        keys.Should().BeEmpty();
        rejected.Should().Be(expected);
    }
}
