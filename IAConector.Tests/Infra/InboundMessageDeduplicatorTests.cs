using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;

namespace IAConector.Tests.Infra;

public class InboundMessageDeduplicatorTests {

    [Fact]
    public void A_redelivered_message_is_registered_only_once() {
        var deduplicator = new InboundMessageDeduplicator();

        deduplicator.TryRegister(Message("1001", "7")).Should().BeTrue();
        deduplicator.TryRegister(Message("1001", "7")).Should().BeFalse();
    }

    [Fact]
    public void Same_message_id_in_another_chat_or_channel_is_a_different_message() {
        var deduplicator = new InboundMessageDeduplicator();
        deduplicator.TryRegister(Message("1001", "7"));

        deduplicator.TryRegister(Message("2002", "7")).Should().BeTrue();
        deduplicator.TryRegister(Message("1001", "7", ChatChannel.WhatsApp)).Should().BeTrue();
    }

    [Fact]
    public void Forgotten_message_can_be_registered_again() {
        var deduplicator = new InboundMessageDeduplicator();
        deduplicator.TryRegister(Message("1001", "7"));

        deduplicator.Forget(Message("1001", "7"));

        deduplicator.TryRegister(Message("1001", "7")).Should().BeTrue();
    }

    [Fact]
    public void Only_the_most_recent_messages_are_remembered() {
        var deduplicator = new InboundMessageDeduplicator(capacity: 2);
        deduplicator.TryRegister(Message("1001", "1"));
        deduplicator.TryRegister(Message("1001", "2"));
        deduplicator.TryRegister(Message("1001", "3"));

        deduplicator.TryRegister(Message("1001", "3")).Should().BeFalse();
        deduplicator.TryRegister(Message("1001", "1")).Should().BeTrue();
    }

    [Fact]
    public void A_message_forgotten_and_registered_again_survives_the_eviction_of_its_old_entry() {
        var deduplicator = new InboundMessageDeduplicator(capacity: 2);
        deduplicator.TryRegister(Message("1001", "1"));
        deduplicator.Forget(Message("1001", "1"));
        deduplicator.TryRegister(Message("1001", "1"));
        deduplicator.TryRegister(Message("1001", "2"));

        deduplicator.TryRegister(Message("1001", "1")).Should().BeFalse();
    }

    private static InboundChatMessage Message(string chatId, string messageId, ChatChannel channel = ChatChannel.Telegram) {
        return new InboundChatMessage {
            MessageId = messageId,
            Channel = channel,
            ConversationId = chatId,
            Sender = new ChatUser { Id = chatId },
            Text = "hola"
        };
    }
}
