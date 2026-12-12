using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Tests.Infra;

public class TelegramWebhookSecretTests {

    private const string _body = """{"update_id":1,"message":{"message_id":7,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"hola"}}""";

    [Fact]
    public async Task Webhook_without_a_configured_secret_rejects_every_update() {
        var result = await Adapter(secret: "").ParseWebhookAsync(Request(header: null));

        result.IsValid.Should().BeFalse();
        result.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task Update_without_the_secret_header_is_rejected() {
        var result = await Adapter(secret: "s3cr3t").ParseWebhookAsync(Request(header: null));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Update_with_a_wrong_secret_is_rejected() {
        var result = await Adapter(secret: "s3cr3t").ParseWebhookAsync(Request(header: "otro"));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task Update_with_the_matching_secret_is_parsed() {
        var result = await Adapter(secret: "s3cr3t").ParseWebhookAsync(Request(header: "s3cr3t"));

        result.IsValid.Should().BeTrue();
        result.Messages.Should().ContainSingle().Which.Text.Should().Be("hola");
    }

    [Fact]
    public async Task Webhook_is_refused_while_polling_is_on() {
        var result = await Adapter(secret: "s3cr3t", usePolling: true).ParseWebhookAsync(Request(header: "s3cr3t"));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task A_message_from_the_webhook_goes_to_the_same_sink_as_polling() {
        var sink = new RecordingSink();

        var outcome = await Adapter(secret: "s3cr3t").DispatchWebhookAsync(Request(header: "s3cr3t"), sink);

        outcome.Should().Be(TelegramWebhookOutcome.Accepted);
        sink.Messages.Should().ContainSingle().Which.Text.Should().Be("hola");
        sink.Callbacks.Should().BeEmpty();
    }

    [Fact]
    public async Task A_pressed_button_from_the_webhook_goes_to_the_callback_dispatcher() {
        var sink = new RecordingSink();
        const string body = """{"update_id":2,"callback_query":{"id":"cb1","data":"cmd:x","from":{"id":1001},"message":{"message_id":9,"chat":{"id":-100123},"message_thread_id":5,"is_topic_message":true}}}""";

        var outcome = await Adapter(secret: "s3cr3t").DispatchWebhookAsync(Request(header: "s3cr3t", body), sink);

        outcome.Should().Be(TelegramWebhookOutcome.Accepted);
        sink.Callbacks.Should().ContainSingle().Which.Data.Should().Be("cmd:x");
        sink.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("{no es json")]
    [InlineData("")]
    [InlineData("[1,2]")]
    [InlineData("""{"update_id":3,"callback_query":5}""")]
    [InlineData("""{"update_id":4,"message":{"message_id":1,"chat":{"id":1.5,"type":"private"},"text":"x"}}""")]
    [InlineData("""{"update_id":5,"message":{"message_id":1,"chat":{"id":1e30,"type":"private"},"text":"x"}}""")]
    [InlineData("""{"update_id":6,"message":{"message_id":1,"chat":{"id":1,"type":"private"},"from":{"id":99999999999999999999},"text":"x"}}""")]
    public async Task A_malformed_body_is_a_bad_request_and_reaches_no_one(string body) {
        var sink = new RecordingSink();

        var outcome = await Adapter(secret: "s3cr3t").DispatchWebhookAsync(Request(header: "s3cr3t", body), sink);

        outcome.Should().Be(TelegramWebhookOutcome.Malformed);
        sink.Messages.Should().BeEmpty();
        sink.Callbacks.Should().BeEmpty();
    }

    [Fact]
    public async Task A_webhook_call_with_a_wrong_secret_is_rejected_before_reading_the_body() {
        var sink = new RecordingSink();

        var outcome = await Adapter(secret: "s3cr3t").DispatchWebhookAsync(Request(header: "otro", "{no es json"), sink);

        outcome.Should().Be(TelegramWebhookOutcome.Rejected);
        sink.Messages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("{no es json")]
    [InlineData("""{"update_id":4,"message":{"message_id":1,"chat":{"id":1.5,"type":"private"},"text":"x"}}""")]
    public async Task The_generic_parse_does_not_throw_on_a_malformed_body(string body) {
        var result = await Adapter(secret: "s3cr3t").ParseWebhookAsync(Request(header: "s3cr3t", body));

        result.IsValid.Should().BeFalse();
    }

    private static TelegramInboundAdapter Adapter(string secret, bool usePolling = false) {
        var options = new TelegramOptions { Enabled = true, UsePolling = usePolling, WebhookSecretToken = secret, BotToken = "t" };
        return new TelegramInboundAdapter(Options.Create(options), Options.Create(new TelegramForumOptions()));
    }

    private static InboundWebhookRequest Request(string? header, string body = _body) {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if(header != null) {
            headers[TelegramInboundAdapter.SecretTokenHeaderName] = header;
        }

        return new InboundWebhookRequest { HttpMethod = "POST", RawBody = body, Headers = headers };
    }

    private sealed class RecordingSink : ITelegramUpdateSink {
        public List<InboundChatMessage> Messages { get; } = [];
        public List<TelegramCallbackQuery> Callbacks { get; } = [];

        public Task OnMessageAsync(InboundChatMessage message, CancellationToken cancellationToken) {
            Messages.Add(message);
            return Task.CompletedTask;
        }

        public Task OnCallbackAsync(TelegramCallbackQuery callback, CancellationToken cancellationToken) {
            Callbacks.Add(callback);
            return Task.CompletedTask;
        }
    }
}
