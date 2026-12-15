using System.Net;
using AwesomeAssertions;
using IAConector.Abstractions.Speech;
using IAConector.Infra.Whisper;
using IAConector.Infra.Whisper.Options;
using IAConector.Tests.Modules.Forum;
using Microsoft.Extensions.Logging.Abstractions;

namespace IAConector.Tests.Infra.Whisper;

public sealed class WhisperVoiceTranscriberTests : IDisposable {

    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "iaconector-voice-tests", Guid.NewGuid().ToString("N"))).FullName;
    private readonly RefusingHandler _http = new();

    public void Dispose() {
        try {
            Directory.Delete(_folder, recursive: true);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
        }
    }

    [Fact]
    public async Task Disabled_transcription_answers_disabled_and_never_looks_for_the_model() {
        var store = Store(new VoiceOptions { Enabled = false });

        var result = await Transcriber(store, new VoiceOptions { Enabled = false }).TranscribeAsync(Path.Combine(_folder, "voice.ogg"));

        result.Outcome.Should().Be(VoiceTranscriptionOutcome.Disabled);
        result.HasText.Should().BeFalse();
        store.CurrentDownload.Should().BeNull();
        _http.Requests.Should().Be(0);
    }

    [Fact]
    public async Task A_configured_model_path_that_does_not_exist_is_unavailable_and_nothing_is_downloaded() {
        var options = new VoiceOptions { ModelPath = Path.Combine(_folder, "no-existe.bin") };
        var store = Store(options);

        var result = await Transcriber(store, options).TranscribeAsync(Path.Combine(_folder, "voice.ogg"));

        result.Outcome.Should().Be(VoiceTranscriptionOutcome.ModelUnavailable);
        store.CurrentDownload.Should().BeNull();
        _http.Requests.Should().Be(0);
    }

    [Fact]
    public void An_unknown_model_name_is_unavailable_and_nothing_is_downloaded() {
        var store = Store(new VoiceOptions { Model = "gigante" });

        store.Check().State.Should().Be(WhisperModelState.Unavailable);

        store.CurrentDownload.Should().BeNull();
        _http.Requests.Should().Be(0);
    }

    [Fact]
    public void A_model_already_in_the_folder_is_ready_without_downloading() {
        var options = new VoiceOptions { Model = "tiny" };
        File.WriteAllBytes(Path.Combine(_folder, "ggml-tiny.bin"), [1]);
        var store = Store(options);

        var status = store.Check();

        status.State.Should().Be(WhisperModelState.Ready);
        status.Path.Should().Be(Path.Combine(_folder, "ggml-tiny.bin"));
        store.CurrentDownload.Should().BeNull();
    }

    [Fact]
    public async Task A_missing_model_starts_one_background_download_and_voice_notes_wait_for_it() {
        var options = new VoiceOptions { Model = "tiny" };
        var store = Store(options);
        _http.Gate = new TaskCompletionSource();

        var first = await Transcriber(store, options).TranscribeAsync(Path.Combine(_folder, "voice.ogg"));
        var second = store.Check();

        first.Outcome.Should().Be(VoiceTranscriptionOutcome.ModelDownloading);
        second.State.Should().Be(WhisperModelState.Downloading);
        _http.Gate.SetResult();
        await store.CurrentDownload!;
        _http.Requests.Should().Be(1);
        _http.LastUri!.ToString().Should().Be($"https://huggingface.co/ggerganov/whisper.cpp/resolve/{WhisperModelCatalog.Revision}/ggml-tiny.bin");
    }

    [Fact]
    public async Task A_failed_download_leaves_no_model_nor_partial_file_and_is_not_retried_at_once() {
        var options = new VoiceOptions { Model = "tiny" };
        var store = Store(options);

        store.Check();
        await store.CurrentDownload!;

        Directory.GetFiles(_folder).Should().BeEmpty();
        store.Check().State.Should().Be(WhisperModelState.Unavailable);
        _http.Requests.Should().Be(1);
    }

    [Fact]
    public async Task A_download_with_the_wrong_content_is_thrown_away() {
        var options = new VoiceOptions { Model = "tiny" };
        _http.Body = new byte[64];
        var store = Store(options);

        store.Check();
        await store.CurrentDownload!;

        Directory.GetFiles(_folder).Should().BeEmpty();
        store.Check().State.Should().Be(WhisperModelState.Unavailable);
    }

    private WhisperModelStore Store(VoiceOptions options) {
        return new WhisperModelStore(new SingleClientFactory(_http), new StaticOptions<VoiceOptions>(options), new ManualTimeProvider(), NullLogger<WhisperModelStore>.Instance) {
            ModelsDirectory = _folder
        };
    }

    private static WhisperVoiceTranscriber Transcriber(WhisperModelStore store, VoiceOptions options) {
        return new WhisperVoiceTranscriber(store, new StaticOptions<VoiceOptions>(options), NullLogger<WhisperVoiceTranscriber>.Instance);
    }

    private sealed class SingleClientFactory(HttpMessageHandler handler) : IHttpClientFactory {
        public HttpClient CreateClient(string name) {
            return new HttpClient(handler, disposeHandler: false);
        }
    }

    private sealed class RefusingHandler : HttpMessageHandler {
        public int Requests { get; private set; }
        public Uri? LastUri { get; private set; }
        public TaskCompletionSource? Gate { get; set; }
        public byte[]? Body { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
            Requests++;
            LastUri = request.RequestUri;
            if(Gate != null) {
                await Gate.Task.WaitAsync(cancellationToken);
            }

            return Body == null
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Body) };
        }
    }
}
