using System.Globalization;
using System.Security.Cryptography;
using IAConector.Abstractions.Hosting;
using IAConector.Infra.Whisper.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IAConector.Infra.Whisper;

public enum WhisperModelState {
    Ready,
    Downloading,
    Unavailable
}

public sealed record WhisperModelStatus(WhisperModelState State, string Path);

public sealed class WhisperModelStore : IDisposable {

    public const string HttpClientName = "whisper-models";

    private const int _bufferBytes = 1024 * 1024;
    private const long _spareDiskBytes = 200L * 1024 * 1024;
    private const int _progressStepPercent = 10;

    private static readonly TimeSpan _retryAfterFailure = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _stalledReadTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan _abandonedPartAge = TimeSpan.FromHours(1);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<VoiceOptions> _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WhisperModelStore> _logger;
    private readonly CancellationTokenSource _stopping = new();
    private readonly object _sync = new();
    private Task? _download;
    private DateTimeOffset? _lastFailure;
    private string? _reportedProblem;

    public WhisperModelStore(IHttpClientFactory httpClientFactory, IOptionsMonitor<VoiceOptions> options, TimeProvider timeProvider, ILogger<WhisperModelStore> logger) {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public string ModelsDirectory { get; init; } = Path.Combine(BotDataPaths.DefaultDirectory(), "models");

    public Task? CurrentDownload {
        get {
            lock(_sync) {
                return _download;
            }
        }
    }

    public WhisperModelStatus Check() {
        var options = _options.CurrentValue;
        if(!string.IsNullOrWhiteSpace(options.ModelPath)) {
            var configured = Path.GetFullPath(Environment.ExpandEnvironmentVariables(options.ModelPath.Trim()));
            if(File.Exists(configured)) {
                return new WhisperModelStatus(WhisperModelState.Ready, configured);
            }

            ReportOnce($"No encuentro el modelo de voz en Voice:ModelPath ({configured}): las notas de voz van sin transcribir.");
            return new WhisperModelStatus(WhisperModelState.Unavailable, configured);
        }

        var model = WhisperModelCatalog.Find(options.Model);
        if(model == null) {
            ReportOnce($"El modelo de voz «{options.Model}» no existe. Usa uno de estos en Voice:Model: {string.Join(", ", WhisperModelCatalog.Names)}.");
            return new WhisperModelStatus(WhisperModelState.Unavailable, string.Empty);
        }

        var target = Path.Combine(ModelsDirectory, model.FileName);
        if(File.Exists(target)) {
            return new WhisperModelStatus(WhisperModelState.Ready, target);
        }

        lock(_sync) {
            if(_download is { IsCompleted: false }) {
                return new WhisperModelStatus(WhisperModelState.Downloading, target);
            }

            if(_lastFailure is { } failedAt && _timeProvider.GetUtcNow() - failedAt < _retryAfterFailure) {
                return new WhisperModelStatus(WhisperModelState.Unavailable, target);
            }

            _download = Task.Run(() => DownloadAsync(model, target, _stopping.Token));
            return new WhisperModelStatus(WhisperModelState.Downloading, target);
        }
    }

    private void ReportOnce(string problem) {
        lock(_sync) {
            if(_reportedProblem == problem) {
                return;
            }

            _reportedProblem = problem;
        }

        _logger.LogWarning("{Problem}", problem);
    }

    private async Task DownloadAsync(WhisperModelFile model, string target, CancellationToken cancellationToken) {
        var folder = Path.GetDirectoryName(target)!;
        var part = $"{target}.{Guid.NewGuid():N}.part";
        try {
            Directory.CreateDirectory(folder);
            DeleteAbandonedParts(folder, model.FileName);
            EnsureFreeSpace(folder, model.SizeBytes);
            _logger.LogInformation("Bajo el modelo de voz {Model} ({Megabytes} MB) a {Folder}; mientras tanto, las notas de voz van sin transcribir.",
                model.FileName, Megabytes(model.SizeBytes), folder);

            var hash = await SaveAsync(model, part, cancellationToken);
            if(!string.Equals(hash, model.Sha256, StringComparison.OrdinalIgnoreCase)) {
                throw new InvalidDataException($"El modelo bajado no coincide con su huella SHA-256 (esperaba {model.Sha256}, llegó {hash}).");
            }

            try {
                File.Move(part, target);
            } catch(IOException) when(File.Exists(target)) {
                File.Delete(part);
            }

            lock(_sync) {
                _lastFailure = null;
            }

            _logger.LogInformation("Modelo de voz listo en {Path}: desde ahora transcribo las notas de voz.", target);
        } catch(OperationCanceledException) when(cancellationToken.IsCancellationRequested) {
            DeleteQuietly(part);
        } catch(Exception ex) {
            DeleteQuietly(part);
            lock(_sync) {
                _lastFailure = _timeProvider.GetUtcNow();
            }

            _logger.LogError(ex, "No pude bajar el modelo de voz {Model}: las notas de voz van sin transcribir. Lo intento de nuevo con la próxima nota de voz, pasados {Minutes} minutos.",
                model.FileName, _retryAfterFailure.TotalMinutes);
        }
    }

    private async Task<string> SaveAsync(WhisperModelFile model, string part, CancellationToken cancellationToken) {
        var http = _httpClientFactory.CreateClient(HttpClientName);
        using var response = await http.GetAsync(model.DownloadUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? model.SizeBytes;
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using(var file = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, _bufferBytes, useAsync: true)) {
            var buffer = new byte[_bufferBytes];
            long received = 0;
            var nextReport = _progressStepPercent;
            while(true) {
                using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                stall.CancelAfter(_stalledReadTimeout);
                var read = await source.ReadAsync(buffer, stall.Token);
                if(read == 0) {
                    break;
                }

                sha.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                received += read;
                var percent = total > 0 ? (int)(received * 100 / total) : 0;
                if(percent >= nextReport && percent < 100) {
                    _logger.LogInformation("Modelo de voz {Model}: {Percent} % ({Received} de {Total} MB).", model.FileName, percent, Megabytes(received), Megabytes(total));
                    nextReport = (percent / _progressStepPercent * _progressStepPercent) + _progressStepPercent;
                }
            }

            if(received != model.SizeBytes) {
                throw new InvalidDataException($"El modelo bajado pesa {received} bytes y debía pesar {model.SizeBytes}.");
            }
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    private void EnsureFreeSpace(string folder, long sizeBytes) {
        long free;
        try {
            free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))!).AvailableFreeSpace;
        } catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException) {
            return;
        }

        if(free < sizeBytes + _spareDiskBytes) {
            throw new IOException($"No hay espacio para el modelo de voz: necesito {Megabytes(sizeBytes + _spareDiskBytes)} MB libres y quedan {Megabytes(free)} MB.");
        }
    }

    private void DeleteAbandonedParts(string folder, string fileName) {
        var cutoff = _timeProvider.GetUtcNow() - _abandonedPartAge;
        foreach(var part in Directory.EnumerateFiles(folder, $"{fileName}.*.part")) {
            if(File.GetLastWriteTimeUtc(part) < cutoff.UtcDateTime) {
                DeleteQuietly(part);
            }
        }
    }

    private void DeleteQuietly(string path) {
        try {
            File.Delete(path);
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            _logger.LogWarning("No pude borrar el archivo a medio bajar {Path}: {Error}", path, ex.Message);
        }
    }

    private static string Megabytes(long bytes) {
        return (bytes / (1024d * 1024d)).ToString("0", CultureInfo.InvariantCulture);
    }

    public void Dispose() {
        _stopping.Cancel();
    }
}
