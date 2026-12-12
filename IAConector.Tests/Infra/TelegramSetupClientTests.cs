using System.Net;
using System.Text;
using AwesomeAssertions;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Tests.Infra;

public sealed class TelegramSetupClientTests {

    private const string _token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0";

    [Fact]
    public async Task GetMe_returns_the_bot_identity() {
        var handler = new StaticHandler(HttpStatusCode.OK, """{"ok":true,"result":{"id":123456789,"is_bot":true,"first_name":"Conector","username":"MiConectorBot"}}""");

        var result = await Client(handler).GetMeAsync(_token, CancellationToken.None);

        result.Ok.Should().BeTrue();
        result.Value.Should().Be(new TelegramBotIdentity(123456789, "MiConectorBot", "Conector"));
        handler.LastUri!.AbsolutePath.Should().Be($"/bot{_token}/getMe");
    }

    [Fact]
    public async Task Rejected_token_is_reported_without_the_token() {
        var handler = new StaticHandler(HttpStatusCode.Unauthorized, """{"ok":false,"error_code":401,"description":"Unauthorized"}""");

        var result = await Client(handler).GetMeAsync(_token, CancellationToken.None);

        result.Ok.Should().BeFalse();
        result.IsUnauthorized.Should().BeTrue();
        result.Error.Should().Be("Unauthorized").And.NotContain(_token);
    }

    [Fact]
    public async Task Conflict_on_getUpdates_says_another_reader_is_active() {
        var handler = new StaticHandler(HttpStatusCode.Conflict, """{"ok":false,"error_code":409,"description":"Conflict: terminated by other getUpdates request"}""");

        var result = await Client(handler).GetUpdatesAsync(_token, 0, 5, CancellationToken.None);

        result.IsConflict.Should().BeTrue();
    }

    [Fact]
    public async Task GetUpdates_returns_the_result_array_and_sends_the_offset() {
        var handler = new StaticHandler(HttpStatusCode.OK, """{"ok":true,"result":[{"update_id":5}]}""");

        var result = await Client(handler).GetUpdatesAsync(_token, 42, 5, CancellationToken.None);

        result.Value.GetArrayLength().Should().Be(1);
        handler.LastBody.Should().Contain("\"offset\":42").And.Contain("\"timeout\":5");
    }

    [Fact]
    public async Task Malformed_token_never_reaches_the_network() {
        var handler = new StaticHandler(HttpStatusCode.OK, "{}");

        var result = await Client(handler).GetMeAsync("no-es-un-token/../getMe", CancellationToken.None);

        result.Ok.Should().BeFalse();
        handler.LastUri.Should().BeNull();
    }

    [Fact]
    public async Task Network_failure_is_reported_without_the_url() {
        var result = await Client(new FailingHandler()).GetMeAsync(_token, CancellationToken.None);

        result.Ok.Should().BeFalse();
        result.Error.Should().StartWith("No pude conectarme con Telegram").And.NotContain(_token);
    }

    [Fact]
    public async Task SendMessage_goes_to_the_topic_as_plain_text() {
        var handler = new StaticHandler(HttpStatusCode.OK, """{"ok":true,"result":{"message_id":9}}""");

        var result = await Client(handler).SendMessageAsync(_token, "-1001", 42, "Terminó el deploy <b>", CancellationToken.None);

        result.Ok.Should().BeTrue();
        handler.LastUri!.AbsolutePath.Should().Be($"/bot{_token}/sendMessage");
        handler.LastBody.Should().Contain("\"chat_id\":\"-1001\"").And.Contain("\"message_thread_id\":42").And.NotContain("parse_mode");
    }

    [Fact]
    public async Task SendMessage_to_general_has_no_thread_and_a_long_text_goes_in_parts() {
        var handler = new StaticHandler(HttpStatusCode.OK, """{"ok":true,"result":{"message_id":9}}""");

        var result = await Client(handler).SendMessageAsync(_token, "-1001", null, new string('a', TelegramSetupClient.MaxMessageChars + 1), CancellationToken.None);

        result.Value.Should().Be(2);
        handler.LastBody.Should().NotContain("message_thread_id").And.Contain("\"text\":\"a\"");
    }

    [Fact]
    public async Task SendMessage_to_a_deleted_topic_reports_the_telegram_error_without_the_token() {
        var handler = new StaticHandler(HttpStatusCode.BadRequest, """{"ok":false,"error_code":400,"description":"Bad Request: message thread not found"}""");

        var result = await Client(handler).SendMessageAsync(_token, "-1001", 42, "hola", CancellationToken.None);

        result.Ok.Should().BeFalse();
        result.Error.Should().Be("Bad Request: message thread not found").And.NotContain(_token);
    }

    private static TelegramSetupClient Client(HttpMessageHandler handler) {
        return new TelegramSetupClient(new HttpClient(handler));
    }

    private sealed class StaticHandler(HttpStatusCode status, string body) : HttpMessageHandler {

        public Uri? LastUri { get; private set; }

        public string? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            LastUri = request.RequestUri;
            LastBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FailingHandler : HttpMessageHandler {

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            throw new HttpRequestException(HttpRequestError.NameResolutionError, $"No such host ({request.RequestUri})");
        }
    }
}
