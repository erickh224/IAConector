using System.Net;
using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;

namespace IAConector.Tests.Infra;

public class TelegramFileSendTests {

    private readonly UploadHandler _handler = new();
    private readonly TelegramOutboundClient _client;

    public TelegramFileSendTests() {
        var options = Microsoft.Extensions.Options.Options.Create(new TelegramOptions { Enabled = true, BotToken = "t" });
        _client = new TelegramOutboundClient(new TelegramBotApi(new HttpClient(_handler), options), options);
    }

    [Fact]
    public async Task One_photo_goes_with_sendPhoto_to_the_topic_and_silently() {
        await _client.SendFilesAsync(Files(Photo("a.png")));

        var (method, body) = _handler.Requests.Should().ContainSingle().Subject;
        method.Should().Be("sendPhoto");
        body.Should().Contain("name=disable_notification").And.Contain("name=message_thread_id").And.Contain("filename=a.png");
    }

    [Fact]
    public async Task Several_photos_go_together_as_one_album() {
        await _client.SendFilesAsync(Files(Photo("a.png"), Photo("b.jpg")));

        var (method, body) = _handler.Requests.Should().ContainSingle().Subject;
        method.Should().Be("sendMediaGroup");
        body.Should().Contain("attach://photo0").And.Contain("attach://photo1").And.Contain("name=photo1");
    }

    [Fact]
    public async Task Pdf_goes_as_a_document_after_the_photos() {
        await _client.SendFilesAsync(Files(Document("informe.pdf"), Photo("a.png")));

        _handler.Requests.Select(r => r.Method).Should().Equal("sendPhoto", "sendDocument");
        _handler.Requests[1].Body.Should().Contain("filename=informe.pdf").And.Contain("name=disable_notification");
    }

    [Fact]
    public async Task Photo_that_telegram_rejects_goes_as_a_document() {
        _handler.Reject("sendPhoto", """{"ok":false,"error_code":400,"description":"Bad Request: PHOTO_INVALID_DIMENSIONS"}""");

        await _client.SendFilesAsync(Files(Photo("panorama.png")));

        _handler.Requests.Select(r => r.Method).Should().Equal("sendPhoto", "sendDocument");
    }

    [Fact]
    public async Task Album_that_telegram_rejects_goes_photo_by_photo() {
        _handler.Reject("sendMediaGroup", """{"ok":false,"error_code":400,"description":"Bad Request: wrong file"}""");

        await _client.SendFilesAsync(Files(Photo("a.png"), Photo("b.png")));

        _handler.Requests.Select(r => r.Method).Should().Equal("sendMediaGroup", "sendPhoto", "sendPhoto");
    }

    [Fact]
    public async Task Deleted_topic_is_not_retried_as_a_document() {
        _handler.Reject("sendPhoto", """{"ok":false,"error_code":400,"description":"Bad Request: message thread not found"}""");

        var act = () => _client.SendFilesAsync(Files(Photo("a.png")));

        await act.Should().ThrowAsync<ChatTopicNotFoundException>();
        _handler.Requests.Should().ContainSingle();
    }

    private static OutboundChatFiles Files(params OutboundChatFile[] files) {
        return new OutboundChatFiles { Channel = ChatChannel.Telegram, ConversationId = "-100123:45", Silent = true, Files = files };
    }

    private static OutboundChatFile Photo(string name) {
        return new OutboundChatFile { FileName = name, Content = [1, 2, 3], MimeType = "image/png", Kind = OutboundChatFileKind.Photo, Caption = name };
    }

    private static OutboundChatFile Document(string name) {
        return new OutboundChatFile { FileName = name, Content = [1, 2, 3], MimeType = "application/pdf", Kind = OutboundChatFileKind.Document };
    }

    private sealed class UploadHandler : HttpMessageHandler {
        private readonly Dictionary<string, string> _rejections = new(StringComparer.Ordinal);

        public List<(string Method, string Body)> Requests { get; } = [];

        public void Reject(string method, string body) {
            _rejections[method] = body;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            var method = request.RequestUri!.AbsolutePath.Split('/').Last();
            Requests.Add((method, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return _rejections.TryGetValue(method, out var rejection)
                ? new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent(rejection) }
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"ok":true,"result":{"message_id":1}}""") };
        }
    }
}
