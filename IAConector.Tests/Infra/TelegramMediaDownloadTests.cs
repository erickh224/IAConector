using System.Net;
using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Infra.Telegram;
using IAConector.Infra.Telegram.Options;
using Moq;

namespace IAConector.Tests.Infra;

public class TelegramMediaDownloadTests {

    private static readonly Microsoft.Extensions.Options.IOptions<TelegramOptions> _options =
        Microsoft.Extensions.Options.Options.Create(new TelegramOptions { Enabled = true, BotToken = "t" });

    [Fact]
    public async Task File_that_telegram_reports_over_20_MB_is_never_downloaded() {
        var handler = new SequenceHandler("""{"ok":true,"result":{"file_id":"f","file_size":31457280,"file_path":"videos/a.mp4"}}""");

        var act = () => new TelegramBotApi(new HttpClient(handler), _options).DownloadFileAsync("f");

        (await act.Should().ThrowAsync<ChatAttachmentTooLargeException>()).Which.SizeBytes.Should().Be(31457280);
        handler.Paths.Should().ContainSingle().Which.Should().EndWith("/getFile");
    }

    [Fact]
    public async Task File_too_big_for_getFile_is_reported_as_too_large() {
        var handler = new SequenceHandler("""{"ok":false,"error_code":400,"description":"Bad Request: file is too big"}""");

        var act = () => new TelegramBotApi(new HttpClient(handler), _options).DownloadFileAsync("f");

        (await act.Should().ThrowAsync<ChatAttachmentTooLargeException>()).Which.MaxBytes.Should().Be(20L * 1024 * 1024);
    }

    [Fact]
    public async Task Attachment_announced_over_20_MB_is_rejected_before_asking_telegram() {
        var botApi = new Mock<ITelegramBotApi>();
        var downloader = new TelegramMediaDownloader(botApi.Object, _options);

        var act = () => downloader.DownloadAsync(new ChatAttachment { ExternalMediaId = "f", MimeType = "video/mp4", SizeBytes = 21L * 1024 * 1024 });

        await act.Should().ThrowAsync<ChatAttachmentTooLargeException>();
        botApi.VerifyNoOtherCalls();
    }

    private sealed class SequenceHandler(params string[] bodies) : HttpMessageHandler {
        private int _next;

        public List<string> Paths { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            Paths.Add(request.RequestUri!.AbsolutePath);
            var body = bodies[Math.Min(_next++, bodies.Length - 1)];
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        }
    }
}
