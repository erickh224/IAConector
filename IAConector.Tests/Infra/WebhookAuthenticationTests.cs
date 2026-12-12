using System.Security.Cryptography;
using System.Text;
using AwesomeAssertions;
using IAConector.Abstractions.Chat.Models;
using IAConector.Infra.GoogleChat;
using IAConector.Infra.GoogleChat.Options;
using IAConector.Infra.WhatsApp;
using IAConector.Infra.WhatsApp.Options;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IAConector.Tests.Infra;

public class WebhookAuthenticationTests {

    private const string _body = """{"entry":[{"changes":[{"value":{"messages":[{"id":"m1","from":"56911111111","type":"text","text":{"body":"hola"}}]}}]}]}""";
    private const string _googleChatBody = """{"type":"MESSAGE","space":{"name":"spaces/A"},"message":{"name":"spaces/A/messages/1","text":"hola","sender":{"name":"users/1"}}}""";

    [Fact]
    public async Task WhatsApp_without_app_secret_rejects_every_post() {
        var adapter = WhatsApp(appSecret: "");

        var result = await adapter.ParseWebhookAsync(Post(_body, ("X-Hub-Signature-256", "sha256=00")));

        result.IsValid.Should().BeFalse();
        result.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task WhatsApp_with_a_wrong_signature_is_rejected() {
        var result = await WhatsApp(appSecret: "secreto").ParseWebhookAsync(Post(_body, ("X-Hub-Signature-256", Sign(_body, "otro"))));

        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task WhatsApp_with_the_right_signature_is_accepted() {
        var result = await WhatsApp(appSecret: "secreto").ParseWebhookAsync(Post(_body, ("X-Hub-Signature-256", Sign(_body, "secreto"))));

        result.IsValid.Should().BeTrue();
        result.Messages.Should().ContainSingle();
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("token", "otro")]
    public async Task WhatsApp_verification_needs_the_configured_token(string configured, string received) {
        var request = new InboundWebhookRequest {
            HttpMethod = "GET",
            QueryParameters = new Dictionary<string, string> { ["hub.mode"] = "subscribe", ["hub.verify_token"] = received, ["hub.challenge"] = "123" }
        };

        var result = await WhatsApp(appSecret: "secreto", verifyToken: configured).ParseWebhookAsync(request);

        result.IsVerificationChallenge.Should().BeFalse();
        result.IsValid.Should().BeFalse();
    }

    [Fact]
    public async Task WhatsApp_verification_echoes_the_challenge_with_the_right_token() {
        var request = new InboundWebhookRequest {
            HttpMethod = "GET",
            QueryParameters = new Dictionary<string, string> { ["hub.mode"] = "subscribe", ["hub.verify_token"] = "token", ["hub.challenge"] = "123" }
        };

        var result = await WhatsApp(appSecret: "secreto", verifyToken: "token").ParseWebhookAsync(request);

        result.VerificationChallenge.Should().Be("123");
    }

    [Fact]
    public async Task Google_chat_without_audience_rejects_every_request() {
        var verifier = new GoogleChatRequestVerifier(new StaticOptions<GoogleChatOptions>(new GoogleChatOptions { Enabled = true }), NullLogger<GoogleChatRequestVerifier>.Instance);

        (await verifier.IsFromGoogleChatAsync("Bearer abc")).Should().BeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Basic abc")]
    public async Task Google_chat_without_a_bearer_token_is_rejected(string? header) {
        var verifier = new GoogleChatRequestVerifier(new StaticOptions<GoogleChatOptions>(new GoogleChatOptions { Enabled = true, Audience = "1234567890" }), NullLogger<GoogleChatRequestVerifier>.Instance);

        (await verifier.IsFromGoogleChatAsync(header)).Should().BeFalse();
    }

    [Fact]
    public async Task Google_chat_with_a_forged_token_is_rejected() {
        var verifier = new GoogleChatRequestVerifier(new StaticOptions<GoogleChatOptions>(new GoogleChatOptions { Enabled = true, Audience = "1234567890" }), NullLogger<GoogleChatRequestVerifier>.Instance);

        (await verifier.IsFromGoogleChatAsync("Bearer no.es-un.jwt")).Should().BeFalse();
    }

    [Fact]
    public async Task Google_chat_adapter_drops_unverified_requests() {
        var adapter = new GoogleChatInboundAdapter(MsOptions.Create(new GoogleChatOptions { Enabled = true }), new FixedVerifier(false));

        var result = await adapter.ParseWebhookAsync(Post(_googleChatBody, ("Authorization", "Bearer x")));

        result.IsValid.Should().BeFalse();
        result.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task Google_chat_adapter_parses_verified_requests() {
        var adapter = new GoogleChatInboundAdapter(MsOptions.Create(new GoogleChatOptions { Enabled = true }), new FixedVerifier(true));

        var result = await adapter.ParseWebhookAsync(Post(_googleChatBody, ("Authorization", "Bearer x")));

        result.Messages.Should().ContainSingle().Which.Sender.Id.Should().Be("users/1");
    }

    [Theory]
    [InlineData("https://bot.midominio.cl/api/v1/webhooks/google-chat", true)]
    [InlineData("1234567890", false)]
    public void Google_chat_audience_kind_is_read_from_its_shape(string audience, bool isUrl) {
        GoogleChatRequestVerifier.IsEndpointUrl(audience).Should().Be(isUrl);
    }

    private static WhatsAppInboundAdapter WhatsApp(string appSecret, string verifyToken = "token") {
        return new WhatsAppInboundAdapter(MsOptions.Create(new WhatsAppOptions { Enabled = true, AppSecret = appSecret, VerifyToken = verifyToken }));
    }

    private static InboundWebhookRequest Post(string body, params (string Name, string Value)[] headers) {
        return new InboundWebhookRequest {
            HttpMethod = "POST",
            RawBody = body,
            Headers = headers.ToDictionary(h => h.Name, h => h.Value, StringComparer.OrdinalIgnoreCase)
        };
    }

    private static string Sign(string body, string secret) {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        return "sha256=" + Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(body))).ToLowerInvariant();
    }

    private sealed class FixedVerifier(bool result) : IGoogleChatRequestVerifier {
        public Task<bool> IsFromGoogleChatAsync(string? authorizationHeader, CancellationToken cancellationToken = default) => Task.FromResult(result);
    }
}
