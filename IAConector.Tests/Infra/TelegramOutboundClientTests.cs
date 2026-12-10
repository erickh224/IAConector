using System.Net;
using System.Text.Json;
using FluentAssertions;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;

namespace IAConector.Tests.Infra;

public class TelegramOutboundClientTests {

    private readonly RecordingHandler _handler = new();
    private readonly TelegramOutboundClient _client;

    public TelegramOutboundClientTests() {
        var options = Microsoft.Extensions.Options.Options.Create(new TelegramOptions { Enabled = true, BotToken = "t" });
        _client = new TelegramOutboundClient(new TelegramBotApi(new HttpClient(_handler), options), options);
    }

    [Fact]
    public async Task Text_to_a_topic_goes_to_the_chat_with_its_thread() {
        await _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Text = "hola" });

        var body = _handler.Bodies.Should().ContainSingle().Subject;
        body.GetProperty("chat_id").GetString().Should().Be("-100123");
        body.GetProperty("message_thread_id").GetInt64().Should().Be(45);
    }

    [Fact]
    public async Task Text_to_the_private_chat_has_no_thread() {
        await _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "1001", Text = "hola" });

        var body = _handler.Bodies.Should().ContainSingle().Subject;
        body.GetProperty("chat_id").GetString().Should().Be("1001");
        body.TryGetProperty("message_thread_id", out _).Should().BeFalse();
    }

    [Fact]
    public async Task A_reply_survives_the_original_message_being_deleted() {
        await _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Text = "listo", ReplyToMessageId = "77" });

        var reply = _handler.Bodies.Should().ContainSingle().Subject.GetProperty("reply_parameters");
        reply.GetProperty("message_id").GetInt64().Should().Be(77);
        reply.GetProperty("allow_sending_without_reply").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Keyboard_keeps_its_rows_and_mixes_link_and_callback_buttons() {
        await _client.SendKeyboardAsync("-100123:45", "elige", [
            [ChatButton.Link("❗ Soportes", "https://t.me/c/123/45"), new ChatButton("Sí", "cc:ab")],
            [new ChatButton("No", "cc:cd")]
        ], "9");

        var body = _handler.Bodies.Should().ContainSingle().Subject;
        var rows = body.GetProperty("reply_markup").GetProperty("inline_keyboard");
        rows.GetArrayLength().Should().Be(2);
        rows[0][0].GetProperty("url").GetString().Should().Be("https://t.me/c/123/45");
        rows[0][0].TryGetProperty("callback_data", out _).Should().BeFalse();
        rows[0][1].GetProperty("callback_data").GetString().Should().Be("cc:ab");
        rows[1].GetArrayLength().Should().Be(1);
        body.GetProperty("message_thread_id").GetInt64().Should().Be(45);
        body.GetProperty("reply_parameters").GetProperty("message_id").GetInt64().Should().Be(9);
    }

    [Fact]
    public async Task Approval_buttons_land_in_the_topic_that_asked() {
        await _client.SendAsync("-100123:46", Guid.NewGuid(), "herdr_delegate_task", "resumen");

        var body = _handler.Bodies.Should().ContainSingle().Subject;
        body.GetProperty("message_thread_id").GetInt64().Should().Be(46);
    }

    [Fact]
    public async Task Typing_and_progress_follow_the_topic() {
        await _client.SendTypingAsync("-100123:47");
        await _client.StartAsync("-100123:47", "procesando");

        _handler.Bodies.Should().HaveCount(2).And.OnlyContain(b => b.GetProperty("message_thread_id").GetInt64() == 47);
    }

    [Fact]
    public async Task Notice_with_a_box_table_goes_formatted_and_without_box_characters() {
        var notice = "✅ Hermes (#16) terminó\n\n┌──────┬──────┐\n│ Caso │ Qué  │\n├──────┼──────┤\n│ a    │ b    │\n└──────┴──────┘";

        await _client.SendWithButtonsAsync("-100123:45", notice, [new ChatButton("👀 Ver", "ha:v:w1:p1")]);

        var body = _handler.Bodies.Should().ContainSingle().Subject;
        body.GetProperty("parse_mode").GetString().Should().Be("HTML");
        body.GetProperty("text").GetString().Should().StartWith("✅ Hermes (#16) terminó").And.NotContainAny("┌", "│", "└");
        body.GetProperty("reply_markup").GetProperty("inline_keyboard").GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Notice_without_tables_stays_plain_text() {
        await _client.SendWithButtonsAsync("-100123:45", "✅ Hermes (#16) terminó\n\nListo: *nada* que ver", [new ChatButton("👀 Ver", "ha:v:w1:p1")]);

        var body = _handler.Bodies.Should().ContainSingle().Subject;
        body.TryGetProperty("parse_mode", out _).Should().BeFalse();
        body.GetProperty("text").GetString().Should().Be("✅ Hermes (#16) terminó\n\nListo: *nada* que ver");
    }

    private sealed class RecordingHandler : HttpMessageHandler {
        public List<JsonElement> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            var json = await request.Content!.ReadAsStringAsync(cancellationToken);
            Bodies.Add(JsonDocument.Parse(json).RootElement.Clone());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"ok":true,"result":{"message_id":1}}""") };
        }
    }
}
