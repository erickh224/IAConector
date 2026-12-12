using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Options;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.SessionMedia;

public sealed class SessionMediaSenderTests : IDisposable {

    private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "iaconector-sender-tests", Guid.NewGuid().ToString("N"))).FullName;
    private readonly Mock<IChatFileSender> _sender = new();
    private readonly List<OutboundChatFiles> _sent = [];

    public SessionMediaSenderTests() {
        _sender.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _sender.Setup(x => x.SendFilesAsync(It.IsAny<OutboundChatFiles>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatFiles, CancellationToken>((files, _) => _sent.Add(files))
            .Returns(Task.CompletedTask);
    }

    public void Dispose() {
        try {
            Directory.Delete(_root, recursive: true);
        } catch(IOException) {
        }
    }

    [Fact]
    public async Task Referenced_image_and_pdf_go_silently_to_the_conversation() {
        File.WriteAllBytes(Path.Combine(_root, "a.png"), [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1]);
        File.WriteAllBytes(Path.Combine(_root, "b.pdf"), "%PDF-1.4"u8.ToArray());

        var count = await CreateSut().SendReferencedFilesAsync("Listo: ![a](a.png) y el informe b.pdf", _root, ChatChannel.Telegram, "-100123:45");

        count.Should().Be(2);
        var files = _sent.Should().ContainSingle().Subject;
        files.Silent.Should().BeTrue();
        files.ConversationId.Should().Be("-100123:45");
        files.Files.Select(f => (f.FileName, f.Kind, f.Caption)).Should().Equal(("a.png", OutboundChatFileKind.Photo, "a.png"), ("b.pdf", OutboundChatFileKind.Document, null));
    }

    [Fact]
    public async Task Answer_without_files_sends_nothing() {
        var count = await CreateSut().SendReferencedFilesAsync("Listo, sin cambios.", _root, ChatChannel.Telegram, "-100123:45");

        count.Should().Be(0);
        _sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Failure_sending_the_files_is_swallowed() {
        File.WriteAllBytes(Path.Combine(_root, "a.png"), [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1]);
        _sender.Setup(x => x.SendFilesAsync(It.IsAny<OutboundChatFiles>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("Bad Gateway"));

        var count = await CreateSut().SendReferencedFilesAsync("a.png", _root, ChatChannel.Telegram, "-100123:45");

        count.Should().Be(0);
    }

    [Fact]
    public async Task Channel_without_file_support_sends_nothing() {
        File.WriteAllBytes(Path.Combine(_root, "a.png"), [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1]);

        var count = await CreateSut().SendReferencedFilesAsync("a.png", _root, ChatChannel.WhatsApp, "5691234");

        count.Should().Be(0);
        _sent.Should().BeEmpty();
    }

    private SessionMediaSender CreateSut() {
        return new SessionMediaSender([_sender.Object], new StaticOptions<HerdrSessionsOptions>(new HerdrSessionsOptions { AllowedRootPath = _root }), NullLogger<SessionMediaSender>.Instance);
    }
}
