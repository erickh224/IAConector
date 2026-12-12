using System.Net;
using AwesomeAssertions;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;

namespace IAConector.Tests.Infra;

public class TelegramTopicErrorTests {

    private const string _group = "-1009876543210";
    private const string _threadNotFound = """{"ok":false,"error_code":400,"description":"Bad Request: message thread not found"}""";

    [Fact]
    public async Task Send_to_a_deleted_topic_throws_topic_not_found() {
        var act = () => Api(_threadNotFound).SendTextAsync(_group, 45, "hola", null);

        await act.Should().ThrowAsync<ChatTopicNotFoundException>();
    }

    [Fact]
    public async Task Send_with_buttons_to_a_deleted_topic_throws_topic_not_found() {
        var act = () => Api(_threadNotFound).SendTextWithButtonsAsync(_group, 45, "hola", [("Ver", "ha:v:w1:p1")]);

        await act.Should().ThrowAsync<ChatTopicNotFoundException>();
    }

    [Fact]
    public async Task Other_send_failures_stay_generic() {
        var act = () => Api("""{"ok":false,"error_code":400,"description":"Bad Request: chat not found"}""").SendTextAsync(_group, 45, "hola", null);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Deleting_a_topic_that_no_longer_exists_throws_topic_not_found() {
        var act = () => Api("""{"ok":false,"error_code":400,"description":"Bad Request: TOPIC_ID_INVALID"}""").DeleteForumTopicAsync(_group, 45);

        await act.Should().ThrowAsync<ChatTopicNotFoundException>();
    }

    [Fact]
    public async Task Setting_the_icon_a_topic_already_has_is_not_an_error() {
        var applied = await Api("""{"ok":false,"error_code":400,"description":"Bad Request: TOPIC_NOT_MODIFIED"}""").EditForumTopicIconAsync(_group, 45, "5001");

        applied.Should().BeTrue();
    }

    [Fact]
    public async Task Setting_the_icon_of_a_deleted_topic_throws_topic_not_found() {
        var act = () => Api("""{"ok":false,"error_code":400,"description":"Bad Request: TOPIC_ID_INVALID"}""").EditForumTopicIconAsync(_group, 45, "5001");

        await act.Should().ThrowAsync<ChatTopicNotFoundException>();
    }

    [Fact]
    public async Task Setting_the_icon_sends_only_the_icon_so_the_topic_keeps_its_name() {
        var handler = new StaticHandler(HttpStatusCode.OK, """{"ok":true,"result":true}""");

        await Api(handler).EditForumTopicIconAsync(_group, 45, "5001");

        handler.LastPath.Should().EndWith("/editForumTopic");
        handler.LastBody.Should().Contain("\"icon_custom_emoji_id\":\"5001\"").And.Contain("\"message_thread_id\":45").And.NotContain("\"name\"");
    }

    [Fact]
    public async Task Reads_the_topic_icons_telegram_offers() {
        var handler = new StaticHandler(HttpStatusCode.OK, """
            {"ok":true,"result":[
              {"emoji":"💬","custom_emoji_id":"5417915203100613993","type":"custom_emoji"},
              {"emoji":"✅","custom_emoji_id":"5237699328843200968","type":"custom_emoji"},
              {"custom_emoji_id":"1","type":"custom_emoji"}
            ]}
            """);

        var icons = await Api(handler).GetForumTopicIconStickersAsync();

        icons.Should().Equal(("💬", "5417915203100613993"), ("✅", "5237699328843200968"));
    }

    private static TelegramBotApi Api(string errorBody) {
        return Api(new StaticHandler(HttpStatusCode.BadRequest, errorBody));
    }

    private static TelegramBotApi Api(StaticHandler handler) {
        return new TelegramBotApi(new HttpClient(handler), Microsoft.Extensions.Options.Options.Create(new TelegramOptions { Enabled = true, BotToken = "t" }));
    }

    private sealed class StaticHandler(HttpStatusCode status, string body) : HttpMessageHandler {
        public string LastPath { get; private set; } = string.Empty;
        public string LastBody { get; private set; } = string.Empty;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            LastPath = request.RequestUri!.AbsolutePath;
            LastBody = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }
}
