using System.Text.Json;
using FluentAssertions;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;

namespace IAConector.Tests.Infra;

public class TelegramUpdateParserTests {

    private const string ForumChatId = "-1009876543210";

    private static readonly TelegramOptions Options = new() { BotUsername = "test_bot" };
    private static readonly TelegramForumOptions Forum = new() { Mode = TelegramMode.Forum, ForumChatId = ForumChatId };

    [Fact]
    public void Private_message_keeps_the_chat_id_and_has_no_thread() {
        var message = Parse("""{"message":{"message_id":7,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"hola"}}""", Forum);

        message!.ConversationId.Should().Be("1001");
        message.ThreadId.Should().BeNull();
        message.IsBotMentioned.Should().BeTrue();
    }

    [Fact]
    public void Topic_message_in_the_forum_carries_its_thread_and_needs_no_mention() {
        var message = Parse(TopicMessage(ForumChatId, threadId: 45, text: "en qué vas"), Forum);

        message!.ThreadId.Should().Be(45);
        message.ConversationId.Should().Be(ForumChatId + ":45");
        message.IsGroupConversation.Should().BeTrue();
        message.IsBotMentioned.Should().BeTrue();
    }

    [Fact]
    public void General_topic_message_has_no_thread() {
        var message = Parse($$$"""{"message":{"message_id":8,"chat":{"id":{{{ForumChatId}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"text":"resumen"}}""", Forum);

        message!.ThreadId.Should().BeNull();
        message.ConversationId.Should().Be(ForumChatId);
        message.IsBotMentioned.Should().BeTrue();
    }

    [Fact]
    public void Reply_thread_in_a_regular_group_is_not_a_topic() {
        var message = Parse($$$"""{"message":{"message_id":9,"message_thread_id":3,"chat":{"id":{{{ForumChatId}}},"type":"supergroup"},"from":{"id":1001},"text":"x"}}""", Forum);

        message!.ThreadId.Should().BeNull();
    }

    [Fact]
    public void Topic_of_another_group_is_ignored_and_still_needs_a_mention() {
        var message = Parse(TopicMessage("-1001111111111", threadId: 45, text: "hola"), Forum);

        message!.ThreadId.Should().BeNull();
        message.ConversationId.Should().Be("-1001111111111");
        message.IsBotMentioned.Should().BeFalse();
    }

    [Fact]
    public void Private_mode_ignores_forum_threads() {
        var message = Parse(TopicMessage(ForumChatId, threadId: 45, text: "hola"), new TelegramForumOptions { ForumChatId = ForumChatId });

        message!.ThreadId.Should().BeNull();
        message.IsBotMentioned.Should().BeFalse();
    }

    [Theory]
    [InlineData("forum_topic_created", """{"name":"w3 · Soportes","icon_color":7322096}""")]
    [InlineData("forum_topic_closed", "{}")]
    [InlineData("forum_topic_reopened", "{}")]
    [InlineData("forum_topic_edited", """{"name":"nuevo"}""")]
    public void Service_messages_are_ignored(string key, string value) {
        var json = $$$"""{"message":{"message_id":10,"message_thread_id":45,"is_topic_message":true,"chat":{"id":{{{ForumChatId}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"{{{key}}}":{{{value}}}}}""";

        Parse(json, Forum).Should().BeNull();
    }

    [Fact]
    public void Callback_from_a_topic_keeps_its_thread() {
        using var document = JsonDocument.Parse("""{"callback_query":{"id":"cb1","data":"ha:v:w3:p1","from":{"id":1001},"message":{"message_id":50,"message_thread_id":45,"is_topic_message":true,"chat":{"id":CHAT,"type":"supergroup"}}}}""".Replace("CHAT", ForumChatId));

        var callback = TelegramUpdateParser.TryParseCallbackQuery(document.RootElement);

        callback!.ChatId.Should().Be(ForumChatId);
        callback.ThreadId.Should().Be(45);
        callback.FromId.Should().Be("1001");
    }

    [Fact]
    public void Callback_from_the_private_chat_has_no_thread() {
        using var document = JsonDocument.Parse("""{"callback_query":{"id":"cb1","data":"ha:v:w3:p1","from":{"id":1001},"message":{"message_id":50,"chat":{"id":1001,"type":"private"}}}}""");

        TelegramUpdateParser.TryParseCallbackQuery(document.RootElement)!.ThreadId.Should().BeNull();
    }

    [Fact]
    public void Edited_message_is_ignored_so_fixing_a_typo_does_not_resend_the_prompt() {
        Parse("""{"edited_message":{"message_id":7,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"hola"}}""", Forum).Should().BeNull();
    }

    [Fact]
    public void Polling_does_not_ask_telegram_for_edited_messages() {
        TelegramBotApi.AllowedUpdates.Should().BeEquivalentTo("message", "callback_query");
    }

    private static string TopicMessage(string chatId, long threadId, string text) {
        return $$$"""{"message":{"message_id":11,"message_thread_id":{{{threadId}}},"is_topic_message":true,"chat":{"id":{{{chatId}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"text":"{{{text}}}"}}""";
    }

    private static IAConector.Abstractions.Chat.Models.InboundChatMessage? Parse(string json, TelegramForumOptions forum) {
        using var document = JsonDocument.Parse(json);
        return TelegramUpdateParser.TryParseUpdate(document.RootElement, Options, forum);
    }
}
