using IAConector.Abstractions.LocalControl;

namespace IAConector.Abstractions.Diagnostics;

public sealed class BotHealth {

    public const int MaxErrorSummaryLength = 240;

    private readonly Lock _gate = new();
    private string _telegramMode = TelegramModes.Disabled;
    private DateTimeOffset? _telegramSucceededAt;
    private DateTimeOffset? _telegramFailedAt;
    private LastErrorInfo? _lastError;

    public TelegramStatusInfo Telegram {
        get {
            lock(_gate) {
                bool? connected = _telegramMode == TelegramModes.Polling
                    ? _telegramSucceededAt != null && (_telegramFailedAt == null || _telegramSucceededAt >= _telegramFailedAt)
                    : null;
                return new TelegramStatusInfo(_telegramMode, connected, _telegramSucceededAt);
            }
        }
    }

    public LastErrorInfo? LastError {
        get {
            lock(_gate) {
                return _lastError;
            }
        }
    }

    public void SetTelegramMode(string mode) {
        lock(_gate) {
            if(_telegramMode != mode) {
                _telegramMode = mode;
                _telegramSucceededAt = null;
                _telegramFailedAt = null;
            }
        }
    }

    public void TelegramSucceeded(DateTimeOffset at) {
        lock(_gate) {
            _telegramSucceededAt = at;
        }
    }

    public void TelegramFailed(DateTimeOffset at) {
        lock(_gate) {
            _telegramFailedAt = at;
        }
    }

    public void RecordError(DateTimeOffset at, string message) {
        var firstLine = message.ReplaceLineEndings("\n").Split('\n', 2)[0].Trim();
        var summary = firstLine.Length <= MaxErrorSummaryLength ? firstLine : firstLine[..(MaxErrorSummaryLength - 1)] + "…";
        lock(_gate) {
            _lastError = new LastErrorInfo(at, summary);
        }
    }
}
