using IAConector.Infra.Whisper;
using IAConector.Infra.Whisper.Options;
using Microsoft.Extensions.Options;

namespace IAConector.Worker.Services.Voice;

public sealed class VoiceModelDownloadService : BackgroundService {

    private readonly WhisperModelStore _models;
    private readonly IOptionsMonitor<VoiceOptions> _options;

    public VoiceModelDownloadService(WhisperModelStore models, IOptionsMonitor<VoiceOptions> options) {
        _models = models;
        _options = options;
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) {
        if(_options.CurrentValue.Enabled) {
            _models.Check();
        }

        return Task.CompletedTask;
    }
}
