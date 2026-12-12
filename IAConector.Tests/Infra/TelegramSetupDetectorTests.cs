using System.Text.Json;
using AwesomeAssertions;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Tests.Infra;

public sealed class TelegramSetupDetectorTests {

    private const string _forumMessage = """
        {"update_id": 500, "message": {"message_id": 7, "date": 1765400000,
          "from": {"id": 111222333, "is_bot": false, "first_name": "Ana", "last_name": "Pérez", "username": "anap"},
          "chat": {"id": -1001234567890, "title": "Mis agentes", "type": "supergroup", "is_forum": true},
          "message_thread_id": 1, "text": "hola"}}
        """;

    private const string _privateMessage = """
        {"update_id": 498, "message": {"message_id": 3, "date": 1765399000,
          "from": {"id": 444555666, "is_bot": false, "first_name": "Luis"},
          "chat": {"id": 444555666, "first_name": "Luis", "type": "private"}, "text": "/start"}}
        """;

    private const string _plainGroupMessage = """
        {"update_id": 499, "message": {"message_id": 4, "date": 1765399500,
          "from": {"id": 111222333, "is_bot": false, "first_name": "Ana"},
          "chat": {"id": -4001112223, "title": "Grupo sin temas", "type": "group"}, "text": "hola"}}
        """;

    [Fact]
    public void Message_in_a_forum_gives_the_group_and_its_sender_as_owner() {
        var detection = Detect(_forumMessage);

        detection.ForumGroup.Should().Be(new TelegramSetupChat(-1001234567890, "Mis agentes"));
        detection.OwnerUserId.Should().Be(111222333);
        detection.OwnerName.Should().Be("Ana Pérez");
        detection.GroupWithoutTopics.Should().BeNull();
        detection.NextOffset.Should().Be(501);
    }

    [Fact]
    public void Forum_sender_wins_over_an_older_private_message() {
        var detection = Detect(_privateMessage, _forumMessage);

        detection.OwnerUserId.Should().Be(111222333);
        detection.PrivateMessageSeen.Should().BeTrue();
    }

    [Fact]
    public void Only_a_private_message_gives_the_owner_without_a_group() {
        var detection = Detect(_privateMessage);

        detection.ForumGroup.Should().BeNull();
        detection.OwnerUserId.Should().Be(444555666);
        detection.OwnerName.Should().Be("Luis");
        detection.PrivateMessageSeen.Should().BeTrue();
    }

    [Fact]
    public void Group_without_topics_is_reported_so_the_user_can_enable_them() {
        var detection = Detect(_plainGroupMessage);

        detection.ForumGroup.Should().BeNull();
        detection.GroupWithoutTopics.Should().Be(new TelegramSetupChat(-4001112223, "Grupo sin temas"));
        detection.OwnerUserId.Should().BeNull();
    }

    [Fact]
    public void Group_that_became_a_forum_reports_only_the_forum() {
        var detection = Detect(_plainGroupMessage, _forumMessage);

        detection.ForumGroup!.ChatId.Should().Be(-1001234567890);
        detection.GroupWithoutTopics.Should().BeNull();
    }

    [Fact]
    public void Anonymous_admins_and_bots_are_never_the_owner() {
        var anonymous = """
            {"update_id": 10, "message": {"message_id": 1, "from": {"id": 1087968824, "is_bot": true, "first_name": "Group"},
              "sender_chat": {"id": -1001234567890, "type": "supergroup"},
              "chat": {"id": -1001234567890, "title": "Mis agentes", "type": "supergroup", "is_forum": true}, "text": "hola"}}
            """;

        var detection = Detect(anonymous);

        detection.ForumGroup!.ChatId.Should().Be(-1001234567890);
        detection.OwnerUserId.Should().BeNull();
    }

    [Fact]
    public void Adding_the_bot_to_a_forum_counts_with_whoever_added_it() {
        var added = """
            {"update_id": 20, "my_chat_member": {"date": 1765400000,
              "from": {"id": 111222333, "is_bot": false, "first_name": "Ana"},
              "chat": {"id": -1001234567890, "title": "Mis agentes", "type": "supergroup", "is_forum": true},
              "old_chat_member": {"status": "left"}, "new_chat_member": {"status": "administrator"}}}
            """;

        var detection = Detect(added);

        detection.ForumGroup!.ChatId.Should().Be(-1001234567890);
        detection.OwnerUserId.Should().Be(111222333);
    }

    [Fact]
    public void No_updates_keep_the_current_offset() {
        using var document = JsonDocument.Parse("[]");

        var detection = TelegramSetupDetector.Detect(document.RootElement, currentOffset: 42);

        detection.Should().Be(new TelegramSetupDetection(null, null, null, null, false, 42));
    }

    [Fact]
    public void Updates_without_a_chat_only_move_the_offset() {
        var detection = Detect("""{"update_id": 77, "callback_query": {"id": "x", "data": "y"}}""");

        detection.ForumGroup.Should().BeNull();
        detection.OwnerUserId.Should().BeNull();
        detection.NextOffset.Should().Be(78);
    }

    [Theory]
    [InlineData("123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0", true)]
    [InlineData("  123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0  ", true)]
    [InlineData("123456789:corto", false)]
    [InlineData("AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0", false)]
    [InlineData("123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PAL/../x", false)]
    [InlineData("", false)]
    public void Bot_token_shape_is_checked_before_calling_telegram(string token, bool expected) {
        TelegramSetupDetector.LooksLikeBotToken(token).Should().Be(expected);
    }

    private static TelegramSetupDetection Detect(params string[] updates) {
        using var document = JsonDocument.Parse("[" + string.Join(",", updates) + "]");
        return TelegramSetupDetector.Detect(document.RootElement);
    }
}
