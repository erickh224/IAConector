using FluentAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Tests.Infra;

public class TelegramWebhookSecretTests {

    private const string Body = """{"update_id":1,"message":{"message_id":7,"chat":{"id":1001,"type":"private"},"from":{"id":1001},"text":"hola"}}""";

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

    private static TelegramInboundAdapter Adapter(string secret, bool usePolling = false) {
        var options = new TelegramOptions { Enabled = true, UsePolling = usePolling, WebhookSecretToken = secret, BotToken = "t" };
        return new TelegramInboundAdapter(Options.Create(options), Options.Create(new TelegramForumOptions()));
    }

    private static InboundWebhookRequest Request(string? header) {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if(header != null) {
            headers[TelegramInboundAdapter.SecretTokenHeaderName] = header;
        }

        return new InboundWebhookRequest { HttpMethod = "POST", RawBody = Body, Headers = headers };
    }
}
