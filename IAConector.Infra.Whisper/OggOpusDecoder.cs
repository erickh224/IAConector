using Concentus;
using Concentus.Oggfile;

namespace IAConector.Infra.Whisper;

public static class OggOpusDecoder {

    public const int SampleRate = 16000;

    private const float _fullScale = 32768f;

    public static float[] Decode(Stream ogg, int maxSeconds) {
        var maxSamples = (long)maxSeconds * SampleRate;
        var reader = new OpusOggReadStream(OpusCodecFactory.CreateDecoder(SampleRate, 1), ogg);
        var samples = new List<float>(SampleRate * 30);
        while(reader.HasNextPacket) {
            var packet = reader.DecodeNextPacket();
            if(packet == null || packet.Length == 0) {
                continue;
            }

            if(samples.Count + packet.Length > maxSamples) {
                throw new VoiceNoteTooLongException(maxSeconds);
            }

            foreach(var sample in packet) {
                samples.Add(sample / _fullScale);
            }
        }

        return samples.Count == 0 && !string.IsNullOrEmpty(reader.LastError)
            ? throw new InvalidDataException($"No pude leer el audio OGG/Opus: {reader.LastError}")
            : samples.ToArray();
    }
}
