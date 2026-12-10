using FluentAssertions;
using Maxxa.Shared.Abstractions.Chat;

namespace IAConector.Tests.Modules.Forum;

public class ChatAddressTests {

    [Theory]
    [InlineData("-1009876543210:45", "-1009876543210", 45L)]
    [InlineData("-1009876543210", "-1009876543210", null)]
    [InlineData("1892937983", "1892937983", null)]
    [InlineData("spaces/AAAA", "spaces/AAAA", null)]
    public void Parse_splits_chat_and_topic(string conversationId, string chatId, long? threadId) {
        var address = ChatAddress.Parse(conversationId);

        address.ChatId.Should().Be(chatId);
        address.ThreadId.Should().Be(threadId);
        address.ToString().Should().Be(conversationId);
    }

    [Theory]
    [InlineData("-100123:0")]
    [InlineData("-100123:abc")]
    [InlineData("-100123:")]
    public void A_suffix_that_is_not_a_topic_stays_in_the_chat_id(string conversationId) {
        var address = ChatAddress.Parse(conversationId);

        address.ThreadId.Should().BeNull();
        address.ChatId.Should().Be(conversationId);
    }

    [Fact]
    public void Each_topic_is_its_own_conversation_key_inside_the_same_chat() {
        var general = new ChatAddress("-100123");
        var topicA = new ChatAddress("-100123", 45);
        var topicB = new ChatAddress("-100123", 46);

        new[] { general.ToString(), topicA.ToString(), topicB.ToString() }.Should().OnlyHaveUniqueItems();
        topicA.Chat.Should().Be(general);
        topicA.ToString().Length.Should().BeLessThanOrEqualTo(120);
    }

    [Fact]
    public void Empty_conversation_is_rejected() {
        var act = () => ChatAddress.Parse(" ");

        act.Should().Throw<FormatException>();
    }
}
