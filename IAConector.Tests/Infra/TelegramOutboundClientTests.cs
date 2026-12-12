using System.Net;
using System.Text.Json;
using AwesomeAssertions;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;

namespace IAConector.Tests.Infra;

public class TelegramOutboundClientTests {

    private readonly RecordingHandler _handler = new();
    private readonly TelegramBotApi _api;
    private readonly TelegramOutboundClient _client;

    public TelegramOutboundClientTests() {
        var options = Microsoft.Extensions.Options.Options.Create(new TelegramOptions { Enabled = true, BotToken = "t" });
        _api = new TelegramBotApi(new HttpClient(_handler), options);
        _client = new TelegramOutboundClient(_api, options);
    }

    [Fact]
    public async Task A_text_request_opens_the_reply_in_its_topic_with_a_short_placeholder() {
        await _client.RequestTextAsync("-100123:45", "✍️ Escribe tu respuesta", new string('x', 80));

        var body = _handler.Bodies.Should().ContainSingle().Subject;
        body.GetProperty("message_thread_id").GetInt64().Should().Be(45);
        body.GetProperty("text").GetString().Should().Be("✍️ Escribe tu respuesta");
        var markup = body.GetProperty("reply_markup");
        markup.GetProperty("force_reply").GetBoolean().Should().BeTrue();
        markup.GetProperty("input_field_placeholder").GetString().Should().HaveLength(64);
        markup.TryGetProperty("selective", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Editing_a_message_with_buttons_replaces_its_keyboard_one_button_per_row() {
        await _api.EditMessageTextWithButtonsAsync("-100123", 77, "¿Qué frutas?", [("☑ Manzana", "hd:ab.2:1"), ("✅ Enviar", "hd:ab.2:send")]);

        var body = _handler.Bodies.Should().ContainSingle().Subject;
        body.GetProperty("message_id").GetInt64().Should().Be(77);
        body.GetProperty("text").GetString().Should().Be("¿Qué frutas?");
        var rows = body.GetProperty("reply_markup").GetProperty("inline_keyboard");
        rows.GetArrayLength().Should().Be(2);
        rows[0][0].GetProperty("text").GetString().Should().Be("☑ Manzana");
        rows[1][0].GetProperty("callback_data").GetString().Should().Be("hd:ab.2:send");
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

    [Fact]
    public async Task Long_reply_rings_only_on_its_first_part() {
        await _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", ReplyToMessageId = "9", Text = LongText(3) });

        _handler.Bodies.Should().HaveCount(3);
        _handler.Bodies[0].TryGetProperty("disable_notification", out _).Should().BeFalse();
        _handler.Bodies[0].GetProperty("reply_parameters").GetProperty("message_id").GetInt64().Should().Be(9);
        _handler.Bodies.Skip(1).Select(b => b.GetProperty("disable_notification").GetBoolean()).Should().AllBeEquivalentTo(true);
        _handler.Bodies.Skip(1).Select(b => b.TryGetProperty("reply_parameters", out _)).Should().AllBeEquivalentTo(false);
    }

    [Fact]
    public async Task Buttons_of_a_long_reply_go_in_one_row_under_its_last_part_only() {
        var message = new OutboundChatMessage {
            Channel = ChatChannel.Telegram,
            ConversationId = "-100123:45",
            Text = LongText(3),
            Buttons = [new ChatButton("🔍 Pasos", "ht:p:x"), new ChatButton("📄 PDF", "ht:f:x")]
        };

        await _client.SendTextAsync(message);

        _handler.Bodies.Should().HaveCount(3);
        _handler.Bodies.Take(2).Select(b => b.TryGetProperty("reply_markup", out _)).Should().AllBeEquivalentTo(false);
        var rows = _handler.Bodies[2].GetProperty("reply_markup").GetProperty("inline_keyboard");
        rows.GetArrayLength().Should().Be(1);
        rows[0].EnumerateArray().Select(b => b.GetProperty("callback_data").GetString()).Should().Equal("ht:p:x", "ht:f:x");
        _handler.Bodies[2].GetProperty("parse_mode").GetString().Should().Be("HTML");
    }

    [Fact]
    public async Task A_reply_without_buttons_has_no_keyboard() {
        await _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Text = "hola" });

        _handler.Bodies.Should().ContainSingle().Which.TryGetProperty("reply_markup", out _).Should().BeFalse();
    }

    [Fact]
    public async Task Silent_message_never_rings() {
        await _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Text = "hola", Silent = true });

        _handler.Bodies.Should().ContainSingle().Which.GetProperty("disable_notification").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Reply_cut_mid_way_reports_the_parts_that_went_out_and_a_retry_sends_only_the_rest() {
        var text = LongText(3);
        _handler.FailRequest = 2;

        var act = () => _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Text = text });

        var failure = (await act.Should().ThrowAsync<ChatPartialDeliveryException>()).Which;
        failure.DeliveredParts.Should().Be(1);
        failure.TotalParts.Should().Be(3);

        _handler.Bodies.Clear();
        _handler.FailRequest = 0;
        await _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Text = text, SkipParts = failure.DeliveredParts });

        _handler.Bodies.Should().HaveCount(2).And.OnlyContain(b => b.GetProperty("disable_notification").GetBoolean());
        _handler.Bodies[0].GetProperty("text").GetString().Should().Contain("bloque 2");
    }

    [Fact]
    public async Task Later_part_timing_out_is_reported_as_a_partial_delivery() {
        _handler.TimeOutRequest = 2;

        var act = () => _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Text = LongText(3) });

        var failure = (await act.Should().ThrowAsync<ChatPartialDeliveryException>()).Which;
        failure.DeliveredParts.Should().Be(1);
        failure.InnerException.Should().BeOfType<TaskCanceledException>();
    }

    [Fact]
    public async Task Caller_cancelling_mid_way_is_not_reported_as_a_partial_delivery() {
        using var cancellation = new CancellationTokenSource();
        _handler.CancelOnRequest = (2, cancellation);

        var act = () => _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Text = LongText(3) }, cancellation.Token);

        (await act.Should().ThrowAsync<OperationCanceledException>()).Which.Should().NotBeOfType<ChatPartialDeliveryException>();
    }

    [Fact]
    public async Task First_part_failing_is_reported_as_the_original_error() {
        _handler.FailRequest = 1;

        var act = () => _client.SendTextAsync(new OutboundChatMessage { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Text = LongText(2) });

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    private static string LongText(int blocks) {
        return string.Join("\n\n", Enumerable.Range(1, blocks).Select(i => $"bloque {i}\n" + new string('x', 3500)));
    }

    private sealed class RecordingHandler : HttpMessageHandler {
        private int _requests;

        public List<JsonElement> Bodies { get; } = [];

        /// <summary>Número de pedido (desde 1) que Telegram rechaza; 0: ninguno.</summary>
        public int FailRequest { get; set; }

        /// <summary>Número de pedido que no responde y vence como el timeout de HttpClient, sin que nadie lo cancele.</summary>
        public int TimeOutRequest { get; set; }

        public (int Request, CancellationTokenSource Source)? CancelOnRequest { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            ++_requests;
            if(_requests == TimeOutRequest) {
                throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.", new TimeoutException());
            }

            if(CancelOnRequest is { } cancel && _requests == cancel.Request) {
                await cancel.Source.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
            }

            if(_requests == FailRequest) {
                return new HttpResponseMessage(HttpStatusCode.BadGateway) { Content = new StringContent("""{"ok":false,"error_code":502,"description":"Bad Gateway"}""") };
            }

            var json = await request.Content!.ReadAsStringAsync(cancellationToken);
            Bodies.Add(JsonDocument.Parse(json).RootElement.Clone());
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"ok":true,"result":{"message_id":1}}""") };
        }
    }
}
