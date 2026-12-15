using AwesomeAssertions;
using Concentus;
using Concentus.Enums;
using Concentus.Oggfile;
using IAConector.Infra.Whisper;

namespace IAConector.Tests.Infra.Whisper;

public class OggOpusDecoderTests {

    private const int _telegramSampleRate = 48000;

    [Fact]
    public void A_telegram_like_ogg_opus_note_decodes_to_16_khz_mono_samples() {
        using var ogg = OggOpusNote(seconds: 2);

        var samples = OggOpusDecoder.Decode(ogg, maxSeconds: 60);

        samples.Length.Should().BeInRange(OggOpusDecoder.SampleRate * 2 - 1000, OggOpusDecoder.SampleRate * 2 + 1000);
        samples.Max(Math.Abs).Should().BeGreaterThan(0.05f).And.BeLessThanOrEqualTo(1f);
    }

    [Fact]
    public void A_note_longer_than_the_limit_is_refused() {
        using var ogg = OggOpusNote(seconds: 3);

        var decode = () => OggOpusDecoder.Decode(ogg, maxSeconds: 1);

        decode.Should().Throw<VoiceNoteTooLongException>().Which.MaxSeconds.Should().Be(1);
    }

    [Fact]
    public void Bytes_that_are_not_ogg_are_not_audio() {
        using var garbage = new MemoryStream("esto no es un audio"u8.ToArray());

        var decode = () => OggOpusDecoder.Decode(garbage, maxSeconds: 60);

        decode.Should().Throw<InvalidDataException>();
    }

    private static MemoryStream OggOpusNote(int seconds) {
        var output = new MemoryStream();
        var encoder = OpusCodecFactory.CreateEncoder(_telegramSampleRate, 1, OpusApplication.OPUS_APPLICATION_VOIP);
        var writer = new OpusOggWriteStream(encoder, output, null, _telegramSampleRate, leaveOpen: true);
        var tone = Enumerable.Range(0, _telegramSampleRate * seconds)
            .Select(i => (short)(Math.Sin(2 * Math.PI * 440 * i / _telegramSampleRate) * 8000))
            .ToArray();
        writer.WriteSamples(tone, 0, tone.Length);
        writer.Finish();
        output.Position = 0;
        return output;
    }
}
