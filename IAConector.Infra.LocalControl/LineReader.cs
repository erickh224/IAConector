using System.Buffers;

namespace IAConector.Infra.LocalControl;

internal enum LineStatus {
    Line,
    End,
    TooLarge,
    TimedOut
}

internal readonly record struct LineResult(LineStatus Status, byte[]? Line = null);

internal sealed class LineReader {

    private const byte _newLine = (byte)'\n';
    private const byte _carriageReturn = (byte)'\r';

    private readonly Stream _stream;
    private readonly int _maxBytes;
    private readonly byte[] _buffer = new byte[4096];
    private int _start;
    private int _end;

    public LineReader(Stream stream, int maxBytes) {
        _stream = stream;
        _maxBytes = maxBytes;
    }

    public async Task<LineResult> ReadAsync(TimeSpan idleTimeout, TimeSpan readTimeout, CancellationToken cancellationToken) {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(idleTimeout);
        var line = new ArrayBufferWriter<byte>();
        var started = false;
        while(true) {
            if(_start < _end) {
                var pending = _buffer.AsSpan(_start, _end - _start);
                var newLine = pending.IndexOf(_newLine);
                var take = newLine >= 0 ? newLine : pending.Length;
                if(line.WrittenCount + take > _maxBytes) {
                    return new LineResult(LineStatus.TooLarge);
                }

                line.Write(pending[..take]);
                _start += take;
                if(!started) {
                    started = true;
                    timeout.CancelAfter(readTimeout);
                }

                if(newLine >= 0) {
                    _start++;
                    var content = line.WrittenSpan;
                    if(content.Length > 0 && content[^1] == _carriageReturn) {
                        content = content[..^1];
                    }

                    return new LineResult(LineStatus.Line, content.ToArray());
                }
            }

            int read;
            try {
                read = await _stream.ReadAsync(_buffer, timeout.Token);
            } catch(OperationCanceledException) when(!cancellationToken.IsCancellationRequested) {
                return new LineResult(LineStatus.TimedOut);
            }

            if(read == 0) {
                return new LineResult(LineStatus.End);
            }

            _start = 0;
            _end = read;
        }
    }
}
