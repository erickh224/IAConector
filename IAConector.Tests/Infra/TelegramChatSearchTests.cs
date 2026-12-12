using System.Net;
using System.Text;
using AwesomeAssertions;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Tests.Infra;

public sealed class TelegramChatSearchTests {

    private const string _token = "123456789:AAHdqTcvCH1vGWJxfSeofSAs0K5PALDsaw0";

    [Fact]
    public async Task CheckToken_explains_a_malformed_token_without_calling_Telegram() {
        var handler = new ScriptedHandler();

        var check = await new TelegramSetupClient(new HttpClient(handler)).CheckTokenAsync("hola", CancellationToken.None);

        check.Ok.Should().BeFalse();
        check.Problem.Should().StartWith("Eso no parece un token de bot");
        handler.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task CheckToken_says_Telegram_does_not_know_a_rejected_token() {
        var handler = new ScriptedHandler((HttpStatusCode.Unauthorized, """{"ok":false,"description":"Unauthorized"}"""));

        var check = await new TelegramSetupClient(new HttpClient(handler)).CheckTokenAsync(_token, CancellationToken.None);

        check.Problem.Should().Be("Telegram no reconoce ese token. Cópialo de nuevo desde @BotFather.");
    }

    [Fact]
    public async Task Search_stops_as_soon_as_a_forum_group_shows_up_and_remembers_the_offset() {
        var handler = new ScriptedHandler(
            (HttpStatusCode.OK, """{"ok":true,"result":[]}"""),
            (HttpStatusCode.OK, """{"ok":true,"result":[{"update_id":7,"message":{"from":{"id":5005,"first_name":"Ana"},"chat":{"id":-1001,"type":"supergroup","is_forum":true,"title":"Equipo"}}}]}"""),
            (HttpStatusCode.OK, """{"ok":true,"result":[]}"""));
        var search = new TelegramChatSearch(new TelegramSetupClient(new HttpClient(handler)), _token);
        var attempts = 0;

        var result = await search.SearchAsync(() => attempts++, CancellationToken.None);
        await search.AcknowledgeAsync(CancellationToken.None);

        result.Detection!.ForumGroup.Should().Be(new TelegramSetupChat(-1001, "Equipo"));
        result.Detection.OwnerUserId.Should().Be(5005);
        attempts.Should().Be(1);
        search.Offset.Should().Be(8);
        handler.Bodies.Last().Should().Contain("\"offset\":8").And.Contain("\"timeout\":0");
    }

    [Fact]
    public async Task Search_reports_another_reader_on_conflict() {
        var handler = new ScriptedHandler((HttpStatusCode.Conflict, """{"ok":false,"description":"Conflict"}"""));
        var search = new TelegramChatSearch(new TelegramSetupClient(new HttpClient(handler)), _token);

        var result = await search.SearchAsync(null, CancellationToken.None);

        result.Ok.Should().BeFalse();
        result.Problem.Should().Be(TelegramChatSearch.ConflictMessage);
    }

    private sealed class ScriptedHandler(params (HttpStatusCode Status, string Body)[] responses) : HttpMessageHandler {
        private int _next;

        public List<Uri> Requests { get; } = [];

        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            Requests.Add(request.RequestUri!);
            Bodies.Add(request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken));
            var (status, body) = responses[Math.Min(_next++, responses.Length - 1)];
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }
}
