using AwesomeAssertions;
using IAConector.Application.Modules.ChatCommands;
using IAConector.Application.Services.Hosting;

namespace IAConector.Tests.Services;

public sealed class AppVersionTests {

    [Theory]
    [InlineData("1.4.0", "1.4.0")]
    [InlineData("1.4.0+0123456789abcdef0123456789abcdef01234567", "1.4.0+0123456")]
    [InlineData("1.0.0-202612111200+abc", "1.0.0-202612111200+abc")]
    [InlineData("2.0.0+", "2.0.0")]
    [InlineData(" ", AppVersion.Unknown)]
    [InlineData(null, AppVersion.Unknown)]
    public void The_commit_after_the_version_is_shortened(string? informational, string expected) {
        AppVersion.Describe(informational).Should().Be(expected);
    }

    [Fact]
    public void Help_ends_with_the_running_version_in_general_and_in_a_topic() {
        ChatCommandHelp.Build(inSessionTopic: false).Should().EndWith(AppVersion.Banner).And.Contain("/version");
        ChatCommandHelp.Build(inSessionTopic: true).Should().EndWith(AppVersion.Banner);
    }

    [Fact]
    public void Version_is_a_general_command_and_in_a_topic_it_goes_to_the_agent() {
        BotCommandCatalog.Find("version", inSessionTopic: false)!.Name.Should().Be(BotCommandCatalog.Version);
        BotCommandCatalog.Find("version", inSessionTopic: true).Should().BeNull();
    }
}
