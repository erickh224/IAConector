using FluentAssertions;
using Maxxa.Shared.Abstractions.Chat;

namespace IAConector.Tests.Modules.Forum;

public class TelegramForumOptionsTests {

    [Fact]
    public void Private_is_the_default_and_never_matches_a_chat() {
        var options = new TelegramForumOptions { ForumChatId = "-1001" };

        options.Mode.Should().Be(TelegramMode.Private);
        options.IsForumChat("-1001").Should().BeFalse();
        options.Validate().Should().BeEmpty();
    }

    [Fact]
    public void Forum_without_chat_id_stays_off_and_warns() {
        var options = new TelegramForumOptions { Mode = TelegramMode.Forum };

        options.IsForumEnabled.Should().BeFalse();
        options.Validate().Should().ContainSingle();
    }

    [Fact]
    public void Forum_matches_only_its_supergroup() {
        var options = new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = "-1009876543210" };

        options.IsForumChat("-1009876543210").Should().BeTrue();
        options.IsForumChat("1001").Should().BeFalse();
        options.Validate().Should().BeEmpty();
    }

    [Fact]
    public void Forum_chat_id_that_is_not_a_supergroup_warns() {
        new TelegramForumOptions { Mode = TelegramMode.Forum, ForumChatId = "12345" }.Validate().Should().ContainSingle();
    }
}
