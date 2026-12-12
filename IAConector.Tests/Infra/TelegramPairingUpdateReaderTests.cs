using System.Text.Json;
using AwesomeAssertions;
using IAConector.Abstractions.Pairing;
using IAConector.Infra.Telegram;

namespace IAConector.Tests.Infra;

public sealed class TelegramPairingUpdateReaderTests {

    [Fact]
    public void Start_with_a_payload_in_a_private_chat_carries_who_sent_it() {
        var signal = Read("""{"update_id":1,"message":{"message_id":5,"chat":{"id":777,"type":"private"},"from":{"id":777,"first_name":"Ana","last_name":"Pérez","username":"ana"},"text":"/start iacABC"}}""");

        signal.Should().Be(new TelegramStartCommand(777, "private", null, 777, "Ana", "Pérez", "ana", "iacABC"));
        ((TelegramStartCommand)signal!).IsPrivateChat.Should().BeTrue();
    }

    [Fact]
    public void Start_addressed_to_this_bot_in_a_group_is_read_and_to_another_bot_is_ignored() {
        var mine = Read("""{"message":{"message_id":5,"chat":{"id":-4001,"type":"group","title":"Equipo"},"from":{"id":777,"first_name":"Ana"},"text":"/start@MiConectorBot iacABC"}}""");
        var other = Read("""{"message":{"message_id":5,"chat":{"id":-4001,"type":"group","title":"Equipo"},"from":{"id":777,"first_name":"Ana"},"text":"/start@OtroBot iacABC"}}""");

        mine.Should().BeOfType<TelegramStartCommand>().Which.IsGroupChat.Should().BeTrue();
        ((TelegramStartCommand)mine!).ChatTitle.Should().Be("Equipo");
        other.Should().BeNull();
    }

    [Theory]
    [InlineData("/start")]
    [InlineData("/startgroup iacABC")]
    [InlineData("hola /start iacABC")]
    [InlineData("/start a b")]
    public void Anything_but_start_with_one_payload_is_not_a_pairing_signal(string text) {
        var json = """{"message":{"message_id":5,"chat":{"id":777,"type":"private"},"from":{"id":777},"text":"TEXT"}}""".Replace("TEXT", text);

        Read(json).Should().BeNull();
    }

    [Fact]
    public void The_migration_service_message_points_to_the_new_supergroup() {
        Read("""{"message":{"message_id":9,"chat":{"id":-4001,"type":"group"},"migrate_to_chat_id":-1004001}}""")
            .Should().Be(new TelegramChatMigrated(-4001, -1004001));
    }

    [Fact]
    public void A_change_in_the_bot_membership_is_read_from_my_chat_member() {
        Read("""{"my_chat_member":{"chat":{"id":-1004001,"type":"supergroup","title":"Equipo"},"from":{"id":777},"old_chat_member":{"status":"member"},"new_chat_member":{"status":"administrator","can_manage_topics":true}}}""")
            .Should().Be(new TelegramBotMembershipChanged(-1004001, "supergroup", "Equipo", "administrator"));
    }

    private static TelegramPairingSignal? Read(string json) {
        using var document = JsonDocument.Parse(json);
        return TelegramPairingUpdateReader.TryRead(document.RootElement, "MiConectorBot");
    }
}
