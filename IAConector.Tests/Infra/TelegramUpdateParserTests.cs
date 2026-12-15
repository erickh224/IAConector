using System.Text.Json;
using AwesomeAssertions;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;

namespace IAConector.Tests.Infra;

public class TelegramUpdateParserTests {

    private const string _forumChatId = "-1009876543210";

    private static readonly TelegramOptions _options = new() { BotUsername = "test_bot" };
    private static readonly TelegramForumOptions _forum = new() { Mode = TelegramMode.Forum, ForumChatId = _forumChatId };

    [Fact]
    public void Private_message_keeps_the_chat_id_and_has_no_thread() {
        var message = Parse("""{"message":{"message_id":7,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"hola"}}""", _forum);

        message!.ConversationId.Should().Be("1001");
        message.ThreadId.Should().BeNull();
        message.IsBotMentioned.Should().BeTrue();
    }

    [Fact]
    public void The_sender_keeps_its_name_and_username() {
        var message = Parse("""{"message":{"message_id":7,"chat":{"id":1001,"type":"private"},"from":{"id":1001,"first_name":"Ana","last_name":"Pérez","username":"anap"},"text":"hola"}}""", _forum);

        message!.Sender.DisplayName.Should().Be("Ana Pérez");
        message.Sender.Username.Should().Be("anap");
    }

    [Fact]
    public void Topic_message_in_the_forum_carries_its_thread_and_needs_no_mention() {
        var message = Parse(TopicMessage(_forumChatId, threadId: 45, text: "en qué vas"), _forum);

        message!.ThreadId.Should().Be(45);
        message.ConversationId.Should().Be(_forumChatId + ":45");
        message.IsGroupConversation.Should().BeTrue();
        message.IsBotMentioned.Should().BeTrue();
    }

    [Fact]
    public void General_topic_message_has_no_thread() {
        var message = Parse($$$"""{"message":{"message_id":8,"chat":{"id":{{{_forumChatId}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"text":"resumen"}}""", _forum);

        message!.ThreadId.Should().BeNull();
        message.ConversationId.Should().Be(_forumChatId);
        message.IsBotMentioned.Should().BeTrue();
    }

    [Fact]
    public void Reply_thread_in_a_regular_group_is_not_a_topic() {
        var message = Parse($$$"""{"message":{"message_id":9,"message_thread_id":3,"chat":{"id":{{{_forumChatId}}},"type":"supergroup"},"from":{"id":1001},"text":"x"}}""", _forum);

        message!.ThreadId.Should().BeNull();
    }

    [Fact]
    public void Topic_of_another_group_is_ignored_and_still_needs_a_mention() {
        var message = Parse(TopicMessage("-1001111111111", threadId: 45, text: "hola"), _forum);

        message!.ThreadId.Should().BeNull();
        message.ConversationId.Should().Be("-1001111111111");
        message.IsBotMentioned.Should().BeFalse();
    }

    [Fact]
    public void Private_mode_ignores_forum_threads() {
        var message = Parse(TopicMessage(_forumChatId, threadId: 45, text: "hola"), new TelegramForumOptions { ForumChatId = _forumChatId });

        message!.ThreadId.Should().BeNull();
        message.IsBotMentioned.Should().BeFalse();
    }

    [Theory]
    [InlineData("forum_topic_created", """{"name":"w3 · Soportes","icon_color":7322096}""")]
    [InlineData("forum_topic_closed", "{}")]
    [InlineData("forum_topic_reopened", "{}")]
    [InlineData("forum_topic_edited", """{"name":"nuevo"}""")]
    public void Service_messages_are_ignored(string key, string value) {
        var json = $$$"""{"message":{"message_id":10,"message_thread_id":45,"is_topic_message":true,"chat":{"id":{{{_forumChatId}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"{{{key}}}":{{{value}}}}}""";

        Parse(json, _forum).Should().BeNull();
    }

    [Fact]
    public void Callback_from_a_topic_keeps_its_thread() {
        using var document = JsonDocument.Parse("""{"callback_query":{"id":"cb1","data":"ha:v:w3:p1","from":{"id":1001},"message":{"message_id":50,"message_thread_id":45,"is_topic_message":true,"chat":{"id":CHAT,"type":"supergroup"}}}}""".Replace("CHAT", _forumChatId));

        var callback = TelegramUpdateParser.TryParseCallbackQuery(document.RootElement);

        callback!.ChatId.Should().Be(_forumChatId);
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
        Parse("""{"edited_message":{"message_id":7,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"hola"}}""", _forum).Should().BeNull();
    }

    [Fact]
    public void Polling_does_not_ask_telegram_for_edited_messages() {
        TelegramBotApi.AllowedUpdates.Should().BeEquivalentTo("message", "callback_query", "my_chat_member");
    }

    [Fact]
    public void Reply_carries_the_replied_message_id_and_its_text() {
        var message = Parse("""{"message":{"message_id":12,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"¿y esto?","reply_to_message":{"message_id":10,"chat":{"id":1001,"type":"private"},"text":"  Terminé la migración.  "}}}""", _forum);

        message!.ReplyToMessageId.Should().Be("10");
        message.QuotedText.Should().Be("Terminé la migración.");
    }

    [Fact]
    public void Selected_quote_wins_over_the_whole_replied_message() {
        var message = Parse("""{"message":{"message_id":12,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"explica","quote":{"text":"la migración","position":9},"reply_to_message":{"message_id":10,"chat":{"id":1001,"type":"private"},"text":"Terminé la migración."}}}""", _forum);

        message!.QuotedText.Should().Be("la migración");
    }

    [Fact]
    public void Reply_to_a_photo_uses_its_caption() {
        var message = Parse("""{"message":{"message_id":12,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"¿qué es?","reply_to_message":{"message_id":10,"chat":{"id":1001,"type":"private"},"photo":[{"file_id":"f"}],"caption":"captura del error"}}}""", _forum);

        message!.QuotedText.Should().Be("captura del error");
    }

    [Fact]
    public void Long_quoted_text_is_trimmed() {
        var longText = new string('a', TelegramUpdateParser.MaxQuotedTextChars + 50);
        var message = Parse($$$$"""{"message":{"message_id":12,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"x","reply_to_message":{"message_id":10,"text":"{{{{longText}}}}"}}}""", _forum);

        message!.QuotedText.Should().HaveLength(TelegramUpdateParser.MaxQuotedTextChars + 1).And.EndWith("…");
    }

    [Fact]
    public void Topic_message_that_replies_to_nothing_has_no_reply() {
        var json = $$$$$"""{"message":{"message_id":60,"message_thread_id":45,"is_topic_message":true,"chat":{"id":{{{{{_forumChatId}}}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"text":"sigue","reply_to_message":{"message_id":45,"forum_topic_created":{"name":"w3 · api"}}}}""";

        var message = Parse(json, _forum);

        message!.ReplyToMessageId.Should().BeNull();
        message.QuotedText.Should().BeNull();
        message.TopicName.Should().Be("w3 · api");
    }

    [Fact]
    public void Explicit_reply_inside_a_topic_does_not_know_the_topic_name() {
        var json = $$$$"""{"message":{"message_id":61,"message_thread_id":45,"is_topic_message":true,"chat":{"id":{{{{_forumChatId}}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"text":"esto no","reply_to_message":{"message_id":58,"message_thread_id":45,"text":"Listo."}}}""";

        Parse(json, _forum)!.TopicName.Should().BeNull();
    }

    [Fact]
    public void Explicit_reply_inside_a_topic_is_kept() {
        var json = $$$$"""{"message":{"message_id":61,"message_thread_id":45,"is_topic_message":true,"chat":{"id":{{{{_forumChatId}}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"text":"esto no","reply_to_message":{"message_id":58,"message_thread_id":45,"text":"Listo, cambié el puerto."}}}""";

        var message = Parse(json, _forum);

        message!.ReplyToMessageId.Should().Be("58");
        message.QuotedText.Should().Be("Listo, cambié el puerto.");
    }

    [Fact]
    public void Message_without_reply_has_no_quote() {
        var message = Parse("""{"message":{"message_id":7,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"hola"}}""", _forum);

        message!.ReplyToMessageId.Should().BeNull();
        message.QuotedText.Should().BeNull();
    }

    [Fact]
    public void Photo_of_an_album_keeps_its_group_and_its_caption() {
        var json = $$$$"""{"message":{"message_id":70,"message_thread_id":45,"is_topic_message":true,"media_group_id":"13579","chat":{"id":{{{{_forumChatId}}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"caption":"compara","photo":[{"file_id":"small","file_size":10},{"file_id":"big","file_size":900}]}}""";

        var message = Parse(json, _forum);

        message!.MediaGroupId.Should().Be("13579");
        message.Text.Should().Be("compara");
        message.Attachments.Should().ContainSingle().Which.ExternalMediaId.Should().Be("big");
    }

    [Fact]
    public void Voice_note_is_marked_as_one_and_an_audio_file_is_not() {
        var voice = Parse("""{"message":{"message_id":72,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"voice":{"file_id":"n1","mime_type":"audio/ogg","duration":4,"file_size":9000}}}""", _forum);
        var audio = Parse("""{"message":{"message_id":73,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"audio":{"file_id":"a1","file_name":"reunion.mp3","mime_type":"audio/mpeg","file_size":9000}}}""", _forum);

        var note = voice!.Attachments.Should().ContainSingle().Subject;
        note.IsVoiceNote.Should().BeTrue();
        note.FileName.Should().Be("voice.ogg");
        note.MimeType.Should().Be("audio/ogg");
        audio!.Attachments.Should().ContainSingle().Which.IsVoiceNote.Should().BeFalse();
    }

    [Fact]
    public void Video_comes_as_an_attachment_with_its_name_and_size() {
        var message = Parse("""{"message":{"message_id":71,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"video":{"file_id":"v1","file_name":"demo.mp4","mime_type":"video/mp4","file_size":2048}}}""", _forum);

        var video = message!.Attachments.Should().ContainSingle().Subject;
        video.ExternalMediaId.Should().Be("v1");
        video.FileName.Should().Be("demo.mp4");
        video.MimeType.Should().Be("video/mp4");
        video.SizeBytes.Should().Be(2048);
        message.MediaGroupId.Should().BeNull();
    }

    [Fact]
    public void Round_video_note_comes_as_an_mp4_attachment() {
        var message = Parse("""{"message":{"message_id":72,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"video_note":{"file_id":"n1","length":240}}}""", _forum);

        message!.Attachments.Should().ContainSingle().Which.MimeType.Should().Be("video/mp4");
    }

    private static string TopicMessage(string chatId, long threadId, string text) {
        return $$$"""{"message":{"message_id":11,"message_thread_id":{{{threadId}}},"is_topic_message":true,"chat":{"id":{{{chatId}}},"type":"supergroup","is_forum":true},"from":{"id":1001},"text":"{{{text}}}"}}""";
    }

    private static IAConector.Abstractions.Chat.Models.InboundChatMessage? Parse(string json, TelegramForumOptions forum) {
        using var document = JsonDocument.Parse(json);
        return TelegramUpdateParser.TryParseUpdate(document.RootElement, _options, forum);
    }
}
