using System.IO.Pipelines;
using System.Text;
using AwesomeAssertions;
using IAConector.Infra.LocalControl;

namespace IAConector.Tests.Infra.LocalControl;

public class LineReaderTests {

    private static readonly TimeSpan _long = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task Lines_split_on_newline_and_drop_the_carriage_return() {
        var reader = new LineReader(new MemoryStream("{\"a\":1}\r\n{\"b\":2}\n"u8.ToArray()), 1024);

        (await TextAsync(reader)).Should().Be("{\"a\":1}");
        (await TextAsync(reader)).Should().Be("{\"b\":2}");
        (await reader.ReadAsync(_long, _long, CancellationToken.None)).Status.Should().Be(LineStatus.End);
    }

    [Fact]
    public async Task A_line_longer_than_the_limit_is_refused_without_reading_it_all() {
        var reader = new LineReader(new MemoryStream(Encoding.UTF8.GetBytes(new string('x', 100) + "\n")), 64);

        (await reader.ReadAsync(_long, _long, CancellationToken.None)).Status.Should().Be(LineStatus.TooLarge);
    }

    [Fact]
    public async Task A_line_exactly_at_the_limit_is_accepted() {
        var reader = new LineReader(new MemoryStream(Encoding.UTF8.GetBytes(new string('x', 64) + "\n")), 64);

        (await reader.ReadAsync(_long, _long, CancellationToken.None)).Line.Should().HaveCount(64);
    }

    [Fact]
    public async Task A_line_cut_by_the_end_of_the_stream_is_not_returned() {
        var reader = new LineReader(new MemoryStream("{\"op\":\"ping\""u8.ToArray()), 1024);

        (await reader.ReadAsync(_long, _long, CancellationToken.None)).Status.Should().Be(LineStatus.End);
    }

    [Fact]
    public async Task Waiting_too_long_for_a_request_times_out() {
        var pipe = new Pipe();
        var reader = new LineReader(pipe.Reader.AsStream(), 1024);

        var result = await reader.ReadAsync(TimeSpan.FromMilliseconds(100), _long, CancellationToken.None);

        result.Status.Should().Be(LineStatus.TimedOut);
    }

    [Fact]
    public async Task A_request_that_starts_but_never_ends_times_out_on_the_read_timeout() {
        var pipe = new Pipe();
        await pipe.Writer.WriteAsync("{\"op\":"u8.ToArray());
        var reader = new LineReader(pipe.Reader.AsStream(), 1024);

        var result = await reader.ReadAsync(_long, TimeSpan.FromMilliseconds(100), CancellationToken.None);

        result.Status.Should().Be(LineStatus.TimedOut);
    }

    private static async Task<string> TextAsync(LineReader reader) {
        var result = await reader.ReadAsync(_long, _long, CancellationToken.None);
        result.Status.Should().Be(LineStatus.Line);
        return Encoding.UTF8.GetString(result.Line!);
    }
}
