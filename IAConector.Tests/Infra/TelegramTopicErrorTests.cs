using System.Net;
using FluentAssertions;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using IAConector.Abstractions.Chat;

namespace IAConector.Tests.Infra;

public class TelegramTopicErrorTests {

    private const string Group = "-1009876543210";
    private const string ThreadNotFound = """{"ok":false,"error_code":400,"description":"Bad Request: message thread not found"}""";

    [Fact]
    public async Task Send_to_a_deleted_topic_throws_topic_not_found() {
        var act = () => Api(ThreadNotFound).SendTextAsync(Group, 45, "hola", null);

        await act.Should().ThrowAsync<ChatTopicNotFoundException>();
    }

    [Fact]
    public async Task Send_with_buttons_to_a_deleted_topic_throws_topic_not_found() {
        var act = () => Api(ThreadNotFound).SendTextWithButtonsAsync(Group, 45, "hola", [("Ver", "ha:v:w1:p1")]);

        await act.Should().ThrowAsync<ChatTopicNotFoundException>();
    }

    [Fact]
    public async Task Other_send_failures_stay_generic() {
        var act = () => Api("""{"ok":false,"error_code":400,"description":"Bad Request: chat not found"}""").SendTextAsync(Group, 45, "hola", null);

        await act.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task Deleting_a_topic_that_no_longer_exists_throws_topic_not_found() {
        var act = () => Api("""{"ok":false,"error_code":400,"description":"Bad Request: TOPIC_ID_INVALID"}""").DeleteForumTopicAsync(Group, 45);

        await act.Should().ThrowAsync<ChatTopicNotFoundException>();
    }

    private static TelegramBotApi Api(string errorBody) {
        return new TelegramBotApi(new HttpClient(new StaticHandler(HttpStatusCode.BadRequest, errorBody)),
            Microsoft.Extensions.Options.Options.Create(new TelegramOptions { Enabled = true, BotToken = "t" }));
    }

    private sealed class StaticHandler(HttpStatusCode status, string body) : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}
