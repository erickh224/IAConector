using System.Diagnostics;
using AwesomeAssertions;
using IAConector.Abstractions.Chat;
using IAConector.Abstractions.Chat.Models;
using IAConector.Abstractions.Herdr;
using IAConector.Abstractions.Speech;
using IAConector.Application.Modules.HerdrSessions;
using IAConector.Application.Modules.SessionMedia;
using IAConector.Application.Options;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IAConector.Tests.Modules.SessionMedia;

public sealed class SessionAttachmentInboxTests : IDisposable {

    private const string _conversation = "-1009876543210:45";
    private const string _terminal = "term_a";

    private readonly string _workspace = Path.Combine(Path.GetTempPath(), "iaconector-inbox-tests", Guid.NewGuid().ToString("N"));
    private readonly string _root;
    private readonly string _sessionFolder;
    private readonly string _fallback;
    private readonly Mock<IHerdrSessionManager> _sessions = new();
    private readonly Mock<IHerdrDelegationCoordinator> _coordinator = new();
    private readonly Mock<IChatMediaDownloader> _downloader = new();
    private readonly Mock<IChatOutboundClient> _outbound = new();
    private readonly Mock<IVoiceTranscriber> _transcriber = new();
    private readonly List<string> _prompts = [];
    private readonly List<OutboundChatMessage> _replies = [];
    private readonly List<IChatReactions> _reactions = [];
    private readonly List<HerdrRequester> _requesters = [];
    private HerdrSession _session;
    private bool _queued;
    private string _queuedStatus = "working";

    public SessionAttachmentInboxTests() {
        _root = Directory.CreateDirectory(Path.Combine(_workspace, "source")).FullName;
        _sessionFolder = Directory.CreateDirectory(Path.Combine(_root, "repo")).FullName;
        _fallback = Path.Combine(_workspace, "fallback");
        _session = Session(_sessionFolder);

        _sessions.Setup(x => x.FindAsync(_terminal, It.IsAny<CancellationToken>())).ReturnsAsync(() => _session);
        _coordinator.Setup(x => x.DelegateDirectAsync(_terminal, It.IsAny<string>(), It.IsAny<HerdrRequester>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, HerdrRequester, CancellationToken>((_, prompt, requester, _) => {
                lock(_prompts) {
                    _prompts.Add(prompt);
                    _requesters.Add(requester);
                }
            })
            .ReturnsAsync(() => new HerdrDelegationTicket("d1", _session with { Agent = _session.Agent with { Status = _queued ? _queuedStatus : "idle" } }, _queued, _queued ? 1 : 0));
        _downloader.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _downloader.Setup(x => x.DownloadAsync(It.IsAny<ChatAttachment>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ChatAttachment a, CancellationToken _) => new DownloadedMedia { Content = [1, 2, 3], MimeType = a.MimeType, FileName = a.FileName, SizeBytes = 3 });
        _outbound.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        _outbound.Setup(x => x.SendTextAsync(It.IsAny<OutboundChatMessage>(), It.IsAny<CancellationToken>()))
            .Callback<OutboundChatMessage, CancellationToken>((m, _) => {
                lock(_replies) {
                    _replies.Add(m);
                }
            })
            .Returns(Task.CompletedTask);
    }

    public void Dispose() {
        try {
            var link = Path.Combine(_sessionFolder, ".iaconector");
            if(new DirectoryInfo(link).LinkTarget != null) {
                Directory.Delete(link);
            }

            Directory.Delete(_workspace, recursive: true);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
        }
    }

    [Fact]
    public async Task File_with_caption_is_saved_in_the_session_inbox_and_its_path_goes_to_the_agent() {
        var reply = await CreateSut().AcceptAsync(Message("7", "revisa esto", Document("informe.pdf")), _terminal);

        reply.Should().Be("📤 Enviado.");
        var saved = Directory.GetFiles(Path.Combine(_sessionFolder, ".iaconector", "inbox")).Should().ContainSingle().Subject;
        Path.GetFileName(saved).Should().MatchRegex(@"^\d{8}-\d{6}-informe\.pdf$");
        File.ReadAllBytes(saved).Should().Equal(1, 2, 3);
        _prompts.Should().ContainSingle().Which.Should().Be($"revisa esto\n\nArchivo adjunto: {saved}");
    }

    [Fact]
    public async Task File_without_caption_gets_a_default_text() {
        await CreateSut().AcceptAsync(Message("7", null, Photo()), _terminal);

        _prompts.Should().ContainSingle().Which.Should().StartWith("Te envié un archivo\n\nArchivo adjunto: ").And.EndWith(".jpg");
    }

    [Fact]
    public async Task Only_the_received_file_is_written_in_the_session_folder() {
        await CreateSut().AcceptAsync(Message("7", null, Document("a.txt")), _terminal);

        Directory.GetFiles(_sessionFolder, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(_sessionFolder, path))
            .Should().ContainSingle().Which.Should().MatchRegex(@"^\.iaconector\\inbox\\\d{8}-\d{6}-a\.txt$");
    }

    [Fact]
    public async Task Same_name_twice_never_overwrites() {
        var sut = CreateSut();

        await sut.AcceptAsync(Message("7", null, Document("a.txt")), _terminal);
        await sut.AcceptAsync(Message("8", null, Document("a.txt")), _terminal);

        var names = Directory.GetFiles(Path.Combine(_sessionFolder, ".iaconector", "inbox")).Select(Path.GetFileName).ToList();
        names.Should().HaveCount(2);
        names.Should().Contain(n => n!.EndsWith("-a.txt")).And.Contain(n => n!.EndsWith("-a-2.txt"));
    }

    [Theory]
    [InlineData(@"..\..\..\evil.txt", "evil.txt")]
    [InlineData("../../secret/x:y?.pdf", "x_y_.pdf")]
    [InlineData("...", "-archivo")]
    public async Task Hostile_file_names_stay_inside_the_inbox(string name, string expectedSuffix) {
        await CreateSut().AcceptAsync(Message("7", null, new ChatAttachment { ExternalMediaId = "f", MimeType = "application/octet-stream", FileName = name }), _terminal);

        var inbox = Path.Combine(_sessionFolder, ".iaconector", "inbox");
        var saved = Directory.GetFiles(inbox).Should().ContainSingle().Subject;
        Path.GetDirectoryName(saved).Should().Be(inbox);
        saved.Should().EndWith(expectedSuffix);
    }

    [Fact]
    public async Task Session_folder_outside_the_allowed_root_uses_the_local_inbox_of_its_terminal() {
        var outside = Directory.CreateDirectory(Path.Combine(_workspace, "outside")).FullName;
        _session = Session(outside);

        await CreateSut().AcceptAsync(Message("7", null, Document("a.txt")), _terminal);

        Directory.Exists(Path.Combine(outside, ".iaconector")).Should().BeFalse();
        Directory.GetFiles(Path.Combine(_fallback, _terminal)).Should().ContainSingle();
    }

    [Fact]
    public async Task Inbox_folder_that_links_outside_the_session_is_not_used() {
        var outside = Directory.CreateDirectory(Path.Combine(_workspace, "outside")).FullName;
        if(!DirectoryLinks.TryCreate(Path.Combine(_sessionFolder, ".iaconector"), outside)) {
            return;
        }

        await CreateSut().AcceptAsync(Message("7", null, Document("a.txt")), _terminal);

        Directory.GetFileSystemEntries(outside).Should().BeEmpty();
        Directory.GetFiles(Path.Combine(_fallback, _terminal)).Should().ContainSingle();
    }

    [Fact]
    public async Task Read_only_session_gets_nothing_written_nor_sent() {
        _session = _session with { Writable = false };

        var reply = await CreateSut().AcceptAsync(Message("7", "mira", Document("a.txt")), _terminal);

        reply.Should().Contain("solo lectura");
        Directory.Exists(Path.Combine(_sessionFolder, ".iaconector")).Should().BeFalse();
        _downloader.Verify(x => x.DownloadAsync(It.IsAny<ChatAttachment>(), It.IsAny<CancellationToken>()), Times.Never);
        _prompts.Should().BeEmpty();
    }

    [Fact]
    public async Task File_over_20_MB_is_not_downloaded_and_the_reply_says_why() {
        var reply = await CreateSut().AcceptAsync(Message("7", "mira", Document("video.mp4", 25L * 1024 * 1024)), _terminal);

        reply.Should().Be("⚠️ «video.mp4» pesa 25,0 MB y Telegram solo me deja bajar hasta 20 MB: no se lo envié al agente.");
        _downloader.Verify(x => x.DownloadAsync(It.IsAny<ChatAttachment>(), It.IsAny<CancellationToken>()), Times.Never);
        _prompts.Should().BeEmpty();
    }

    [Fact]
    public async Task File_that_telegram_refuses_for_its_size_gets_the_same_explanation() {
        _downloader.Setup(x => x.DownloadAsync(It.IsAny<ChatAttachment>(), It.IsAny<CancellationToken>())).ThrowsAsync(new ChatAttachmentTooLargeException(null, 20L * 1024 * 1024));

        var reply = await CreateSut().AcceptAsync(Message("7", null, Photo()), _terminal);

        reply.Should().Be("⚠️ La foto pesa demasiado y Telegram solo me deja bajar hasta 20 MB: no se lo envié al agente.");
    }

    [Fact]
    public async Task Busy_session_queues_the_file_like_a_text() {
        _queued = true;

        var reply = await CreateSut().AcceptAsync(Message("7", null, Document("a.txt")), _terminal);

        reply.Should().Be("⏳ Soportes está ocupada: le envío tu archivo apenas se libere.");
        _prompts.Should().ContainSingle();
    }

    [Fact]
    public async Task Album_is_sent_as_one_prompt_with_every_path_once_it_goes_quiet() {
        var sut = CreateSut(TimeProvider.System, TimeSpan.FromMilliseconds(150));

        var first = await sut.AcceptAsync(Message("8", null, Document("b.png"), group: "g1"), _terminal);
        var second = await sut.AcceptAsync(Message("7", "compara estas", Document("a.png"), group: "g1"), _terminal);

        first.Should().BeNull();
        second.Should().BeNull();
        await WaitUntilAsync(() => _replies.Count > 0);

        var prompt = _prompts.Should().ContainSingle().Subject;
        var lines = prompt.Split('\n');
        lines[0].Should().Be("compara estas");
        lines[2].Should().Be("Archivos adjuntos:");
        lines[3].Should().StartWith("- ").And.EndWith("-a.png");
        lines[4].Should().StartWith("- ").And.EndWith("-b.png");
        var reply = _replies.Should().ContainSingle().Subject;
        reply.Text.Should().Be("📤 Envié 2 archivos.");
        reply.ReplyToMessageId.Should().Be("7");
        reply.ConversationId.Should().Be(_conversation);
    }

    [Fact]
    public async Task Text_written_after_an_album_flushes_it_first_and_only_once() {
        var time = new ManualTimeProvider();
        var sut = CreateSut(time, TimeSpan.FromMilliseconds(50));
        await sut.AcceptAsync(Message("7", null, Document("a.png"), group: "g1"), _terminal);
        await sut.AcceptAsync(Message("8", null, Document("b.png"), group: "g1"), _terminal);

        await sut.FlushPendingAsync(ChatChannel.Telegram, _conversation);

        _prompts.Should().ContainSingle().Which.Should().StartWith("Te envié unos archivos");
        _replies.Should().ContainSingle().Which.Text.Should().Be("📤 Envié 2 archivos.");

        time.Advance(TimeSpan.FromSeconds(5));
        await Task.Delay(300);
        _prompts.Should().ContainSingle();
        _replies.Should().ContainSingle();
    }

    [Fact]
    public async Task Album_of_another_conversation_is_not_flushed() {
        var sut = CreateSut(new ManualTimeProvider(), TimeSpan.FromMilliseconds(50));
        await sut.AcceptAsync(Message("7", null, Document("a.png"), group: "g1"), _terminal);

        await sut.FlushPendingAsync(ChatChannel.Telegram, "-1009876543210:46");

        _prompts.Should().BeEmpty();
        await sut.FlushPendingAsync(ChatChannel.Telegram, _conversation);
        _prompts.Should().ContainSingle();
    }

    [Fact]
    public async Task A_file_is_acknowledged_with_a_reaction_and_the_answer_goes_as_a_reply_to_it() {
        var reactions = AcceptingReactions();

        var reply = await CreateSut().AcceptAsync(Message("7", "revisa esto", Document("informe.pdf")), _terminal);

        reply.Should().BeNull();
        reactions.Verify(x => x.ReactAsync(_conversation, "7", ChatReactionEmojis.Seen, It.IsAny<CancellationToken>()), Times.Once);
        _requesters.Should().ContainSingle().Which.MessageId.Should().Be("7");
    }

    [Fact]
    public async Task A_queued_file_gets_the_queued_reaction_and_its_text_fallback_names_si_and_no() {
        _queued = true;
        _queuedStatus = "blocked";
        var reactions = AcceptingReactions();
        await CreateSut().AcceptAsync(Message("7", null, Document("informe.pdf")), _terminal);
        _reactions.Clear();

        var reply = await CreateSut().AcceptAsync(Message("8", null, Document("otro.pdf")), _terminal);

        reactions.Verify(x => x.ReactAsync(_conversation, "7", ChatReactionEmojis.Queued, It.IsAny<CancellationToken>()), Times.Once);
        reply.Should().Contain("está esperando un permiso: respóndelo (/si, /no) y le envío tu archivo");
    }

    [Fact]
    public async Task An_album_is_acknowledged_on_its_first_message_and_answered_as_a_reply_to_it() {
        var reactions = AcceptingReactions();
        var sut = CreateSut(new ManualTimeProvider(), TimeSpan.FromMilliseconds(50));
        await sut.AcceptAsync(Message("9", null, Document("b.png"), group: "g1"), _terminal);
        await sut.AcceptAsync(Message("8", "compara", Document("a.png"), group: "g1"), _terminal);

        await sut.FlushPendingAsync(ChatChannel.Telegram, _conversation);

        _requesters.Should().ContainSingle().Which.MessageId.Should().Be("8");
        reactions.Verify(x => x.ReactAsync(_conversation, "8", ChatReactionEmojis.Seen, It.IsAny<CancellationToken>()), Times.Once);
        _replies.Should().BeEmpty();
    }

    private Mock<IChatReactions> AcceptingReactions() {
        var reactions = new Mock<IChatReactions>();
        reactions.SetupGet(x => x.Channel).Returns(ChatChannel.Telegram);
        reactions.Setup(x => x.ReactAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _reactions.Add(reactions.Object);
        return reactions;
    }

    [Fact]
    public async Task Single_file_after_an_album_reaches_the_agent_after_it() {
        var sut = CreateSut(new ManualTimeProvider(), TimeSpan.FromMilliseconds(50));
        await sut.AcceptAsync(Message("7", "las fotos", Document("a.png"), group: "g1"), _terminal);

        await sut.AcceptAsync(Message("9", "y el informe", Document("informe.pdf")), _terminal);

        _prompts.Should().HaveCount(2);
        _prompts[0].Should().StartWith("las fotos");
        _prompts[1].Should().StartWith("y el informe");
    }

    [Fact]
    public async Task Voice_note_is_transcribed_echoed_and_its_text_reaches_the_agent_like_a_message() {
        var reactions = AcceptingReactions();
        Transcribes(VoiceTranscription.Transcribed("revisa por qué falla el build"));

        var reply = await CreateSut().AcceptAsync(Message("7", null, VoiceNote()), _terminal);

        reply.Should().Be("🎙️ Entendí: revisa por qué falla el build");
        _prompts.Should().ContainSingle().Which.Should().Be("revisa por qué falla el build");
        var saved = Directory.GetFiles(Path.Combine(_sessionFolder, ".iaconector", "inbox")).Should().ContainSingle().Subject;
        saved.Should().EndWith("-voice.ogg");
        _transcriber.Verify(x => x.TranscribeAsync(saved, It.IsAny<CancellationToken>()), Times.Once);
        reactions.Verify(x => x.ReactAsync(_conversation, "7", ChatReactionEmojis.Seen, It.IsAny<CancellationToken>()), Times.Once);
        _requesters.Should().ContainSingle().Which.MessageId.Should().Be("7");
    }

    [Fact]
    public async Task Voice_note_from_the_private_chat_is_echoed_there_and_its_answer_goes_back_there() {
        var reactions = AcceptingReactions();
        Transcribes(VoiceTranscription.Transcribed("qué sesiones están ocupadas"));
        var voice = new InboundChatMessage { MessageId = "8", Channel = ChatChannel.Telegram, ConversationId = "1001", Sender = new ChatUser { Id = "1001" }, Attachments = [VoiceNote()] };

        var reply = await CreateSut().AcceptAsync(voice, _terminal);

        reply.Should().Be("🎙️ Entendí: qué sesiones están ocupadas");
        _prompts.Should().ContainSingle().Which.Should().Be("qué sesiones están ocupadas");
        var requester = _requesters.Should().ContainSingle().Subject;
        requester.ConversationId.Should().Be("1001");
        requester.MessageId.Should().Be("8");
        reactions.Verify(x => x.ReactAsync("1001", "8", ChatReactionEmojis.Seen, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Voice_note_with_a_caption_sends_the_caption_and_then_the_transcript() {
        AcceptingReactions();
        Transcribes(VoiceTranscription.Transcribed("y después corre las pruebas"));

        await CreateSut().AcceptAsync(Message("7", "primero compila", VoiceNote()), _terminal);

        _prompts.Should().ContainSingle().Which.Should().Be("primero compila\n\ny después corre las pruebas");
    }

    [Fact]
    public async Task Voice_note_answering_a_message_carries_the_quote_like_a_text() {
        AcceptingReactions();
        Transcribes(VoiceTranscription.Transcribed("sí, hazlo"));
        var message = Message("7", null, VoiceNote());

        await CreateSut().AcceptAsync(new InboundChatMessage {
            MessageId = message.MessageId,
            Channel = message.Channel,
            ConversationId = message.ConversationId,
            ThreadId = message.ThreadId,
            Sender = message.Sender,
            Attachments = message.Attachments,
            QuotedText = "¿Borro la rama vieja?"
        }, _terminal);

        _prompts.Should().ContainSingle().Which.Should().Be("En respuesta a:\n> ¿Borro la rama vieja?\n\nsí, hazlo");
    }

    [Fact]
    public async Task Transcribed_voice_note_without_reactions_also_says_it_was_sent() {
        Transcribes(VoiceTranscription.Transcribed("hola"));

        var reply = await CreateSut().AcceptAsync(Message("7", null, VoiceNote()), _terminal);

        reply.Should().Be("🎙️ Entendí: hola\n📤 Enviado.");
    }

    [Fact]
    public async Task Transcribed_voice_note_to_a_busy_session_is_queued_as_a_message() {
        _queued = true;
        Transcribes(VoiceTranscription.Transcribed("hola"));

        var reply = await CreateSut().AcceptAsync(Message("7", null, VoiceNote()), _terminal);

        reply.Should().Be("🎙️ Entendí: hola\n⏳ Soportes está ocupada: le envío tu mensaje apenas se libere.");
    }

    [Theory]
    [InlineData(VoiceTranscriptionOutcome.Disabled, "la transcripción de notas de voz está apagada")]
    [InlineData(VoiceTranscriptionOutcome.ModelDownloading, "todavía estoy bajando el modelo de voz")]
    [InlineData(VoiceTranscriptionOutcome.ModelUnavailable, "no tengo el modelo de voz, revisa el log del bot")]
    [InlineData(VoiceTranscriptionOutcome.TooLong, "la nota de voz es más larga de lo que transcribo")]
    [InlineData(VoiceTranscriptionOutcome.Failed, "falló la transcripción, revisa el log del bot")]
    public async Task Voice_note_that_cannot_be_transcribed_reaches_the_agent_as_an_audio_file(VoiceTranscriptionOutcome outcome, string reason) {
        AcceptingReactions();
        Transcribes(VoiceTranscription.Unavailable(outcome));

        var reply = await CreateSut().AcceptAsync(Message("7", "mira", VoiceNote()), _terminal);

        reply.Should().Be($"🎙️ No la transcribí: {reason}. Al agente le llega el audio.");
        var saved = Directory.GetFiles(Path.Combine(_sessionFolder, ".iaconector", "inbox")).Should().ContainSingle().Subject;
        _prompts.Should().ContainSingle().Which.Should().Be($"mira\n\nArchivo adjunto: {saved}");
    }

    [Fact]
    public async Task Voice_note_with_an_empty_transcript_falls_back_to_the_audio_file() {
        AcceptingReactions();
        Transcribes(VoiceTranscription.Transcribed("   "));

        var reply = await CreateSut().AcceptAsync(Message("7", null, VoiceNote()), _terminal);

        reply.Should().Be("🎙️ No la transcribí: no distinguí palabras en el audio. Al agente le llega el audio.");
        _prompts.Should().ContainSingle().Which.Should().StartWith("Te envié un archivo\n\nArchivo adjunto: ").And.EndWith("-voice.ogg");
    }

    [Fact]
    public async Task Transcriber_that_throws_never_loses_the_voice_note() {
        _transcriber.Setup(x => x.TranscribeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("whisper"));

        var reply = await CreateSut().AcceptAsync(Message("7", null, VoiceNote()), _terminal);

        reply.Should().Be("🎙️ No la transcribí: falló la transcripción, revisa el log del bot. Al agente le llega el audio.\n📤 Enviado.");
        _prompts.Should().ContainSingle().Which.Should().EndWith("-voice.ogg");
    }

    [Fact]
    public async Task Audio_file_that_is_not_a_voice_note_keeps_going_as_a_file() {
        AcceptingReactions();

        var reply = await CreateSut().AcceptAsync(Message("7", null, new ChatAttachment { ExternalMediaId = "a1", MimeType = "audio/mpeg", FileName = "reunion.mp3", SizeBytes = 3 }), _terminal);

        reply.Should().BeNull();
        _transcriber.Verify(x => x.TranscribeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _prompts.Should().ContainSingle().Which.Should().StartWith("Te envié un archivo\n\nArchivo adjunto: ").And.EndWith("-reunion.mp3");
    }

    [Fact]
    public async Task Voice_note_that_could_not_be_saved_is_not_transcribed() {
        _session = _session with { Writable = false };

        var reply = await CreateSut().AcceptAsync(Message("7", null, VoiceNote()), _terminal);

        reply.Should().Contain("solo lectura");
        _transcriber.Verify(x => x.TranscribeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        _prompts.Should().BeEmpty();
    }

    private void Transcribes(VoiceTranscription transcription) {
        _transcriber.Setup(x => x.TranscribeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(transcription);
    }

    private static ChatAttachment VoiceNote() {
        return new ChatAttachment { ExternalMediaId = "v1", MimeType = "audio/ogg", FileName = "voice.ogg", SizeBytes = 3, IsVoiceNote = true };
    }

    private SessionAttachmentInbox CreateSut(TimeProvider? time = null, TimeSpan? albumWindow = null) {
        var services = new ServiceCollection();
        services.AddSingleton(_sessions.Object);
        var options = new HerdrSessionsOptions { Enabled = true, AllowedRootPath = _root };

        return new SessionAttachmentInbox(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            _coordinator.Object,
            [_downloader.Object],
            [_outbound.Object],
            _reactions,
            _transcriber.Object,
            new StaticOptions<HerdrSessionsOptions>(options),
            time ?? new ManualTimeProvider(),
            NullLogger<SessionAttachmentInbox>.Instance) {
            FallbackRoot = _fallback,
            AlbumWindow = albumWindow ?? TimeSpan.FromMilliseconds(1500)
        };
    }

    private static async Task WaitUntilAsync(Func<bool> condition) {
        var watch = Stopwatch.StartNew();
        while(!condition()) {
            if(watch.Elapsed > TimeSpan.FromSeconds(10)) {
                throw new TimeoutException("El álbum no se entregó a tiempo.");
            }

            await Task.Delay(20);
        }
    }

    private static HerdrSession Session(string cwd) {
        return new HerdrSession(4, new HerdrAgent("w3:pD", "w3", "w3:t1", "claude", "idle", "Claude Code", cwd, false, TerminalId: _terminal), "Soportes", true);
    }

    private static ChatAttachment Document(string name, long? size = 3) {
        return new ChatAttachment { ExternalMediaId = "f-" + name, MimeType = "application/octet-stream", FileName = name, SizeBytes = size };
    }

    private static ChatAttachment Photo() {
        return new ChatAttachment { ExternalMediaId = "p1", MimeType = "image/jpeg", SizeBytes = 3 };
    }

    private static InboundChatMessage Message(string id, string? caption, ChatAttachment attachment, string? group = null) {
        return new InboundChatMessage {
            MessageId = id,
            Channel = ChatChannel.Telegram,
            ConversationId = _conversation,
            ThreadId = 45,
            Sender = new ChatUser { Id = "1001" },
            Text = caption,
            Attachments = [attachment],
            MediaGroupId = group
        };
    }
}
