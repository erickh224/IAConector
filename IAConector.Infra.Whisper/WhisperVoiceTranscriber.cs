using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using IAConector.Abstractions.Speech;
using IAConector.Infra.Whisper.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Whisper.net;

namespace IAConector.Infra.Whisper;

public sealed partial class WhisperVoiceTranscriber : IVoiceTranscriber {

    private const int _maxThreads = 8;

    private readonly WhisperModelStore _models;
    private readonly IOptionsMonitor<VoiceOptions> _options;
    private readonly ILogger<WhisperVoiceTranscriber> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public WhisperVoiceTranscriber(WhisperModelStore models, IOptionsMonitor<VoiceOptions> options, ILogger<WhisperVoiceTranscriber> logger) {
        _models = models;
        _options = options;
        _logger = logger;
    }

    public async Task<VoiceTranscription> TranscribeAsync(string audioPath, CancellationToken cancellationToken = default) {
        var options = _options.CurrentValue;
        if(!options.Enabled) {
            return VoiceTranscription.Unavailable(VoiceTranscriptionOutcome.Disabled);
        }

        var model = _models.Check();
        switch(model.State) {
            case WhisperModelState.Downloading:
                return VoiceTranscription.Unavailable(VoiceTranscriptionOutcome.ModelDownloading);
            case WhisperModelState.Unavailable:
                return VoiceTranscription.Unavailable(VoiceTranscriptionOutcome.ModelUnavailable);
        }

        await _gate.WaitAsync(cancellationToken);
        try {
            var watch = Stopwatch.StartNew();
            var text = await Task.Run(() => TranscribeFileAsync(audioPath, model.Path, options, cancellationToken), cancellationToken);
            _logger.LogInformation("Transcribí una nota de voz en {Seconds:0.0} s ({Characters} caracteres).", watch.Elapsed.TotalSeconds, text.Length);
            return VoiceTranscription.Transcribed(text);
        } catch(VoiceNoteTooLongException ex) {
            _logger.LogInformation("No transcribo una nota de voz de más de {MaxSeconds} s (Voice:MaxSeconds).", ex.MaxSeconds);
            return VoiceTranscription.Unavailable(VoiceTranscriptionOutcome.TooLong);
        } catch(Exception ex) when(ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested) {
            _logger.LogWarning(ex, "No pude transcribir la nota de voz {Path}.", audioPath);
            return VoiceTranscription.Unavailable(VoiceTranscriptionOutcome.Failed);
        } finally {
            _gate.Release();
        }
    }

    private static async Task<string> TranscribeFileAsync(string audioPath, string modelPath, VoiceOptions options, CancellationToken cancellationToken) {
        float[] samples;
        await using(var audio = File.OpenRead(audioPath)) {
            samples = OggOpusDecoder.Decode(audio, options.MaxSeconds);
        }

        if(samples.Length == 0) {
            return string.Empty;
        }

        using var factory = WhisperFactory.FromPath(modelPath, new WhisperFactoryOptions { UseGpu = false });
        await using var processor = factory.CreateBuilder()
            .WithLanguage(string.IsNullOrWhiteSpace(options.Language) ? "auto" : options.Language.Trim())
            .WithThreads(Math.Clamp(Environment.ProcessorCount / 2, 1, _maxThreads))
            .Build();
        var text = new StringBuilder();
        await foreach(var segment in processor.ProcessAsync(samples, cancellationToken)) {
            text.Append(segment.Text);
        }

        return Whitespace().Replace(text.ToString(), " ").Trim();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
