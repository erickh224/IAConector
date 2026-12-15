namespace IAConector.Infra.Whisper;

public sealed record WhisperModelFile(string Name, string FileName, long SizeBytes, string Sha256) {
    public Uri DownloadUri => new($"https://huggingface.co/ggerganov/whisper.cpp/resolve/{WhisperModelCatalog.Revision}/{FileName}");
}

public static class WhisperModelCatalog {

    public const string Revision = "5359861c739e955e79d9a303bcbc70fb988958b1";

    private static readonly Dictionary<string, WhisperModelFile> _models = new WhisperModelFile[] {
        new("tiny", "ggml-tiny.bin", 77_691_713, "be07e048e1e599ad46341c8d2a135645097a538221678b7acdd1b1919c6e1b21"),
        new("base", "ggml-base.bin", 147_951_465, "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"),
        new("small", "ggml-small.bin", 487_601_967, "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b"),
        new("medium", "ggml-medium.bin", 1_533_763_059, "6c14d5adee5f86394037b4e4e8b59f1673b6cee10e3cf0b11bbdbee79c156208"),
        new("large-v3-turbo", "ggml-large-v3-turbo.bin", 1_624_555_275, "1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69")
    }.ToDictionary(m => m.Name, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyCollection<string> Names => _models.Keys;

    public static WhisperModelFile? Find(string? name) {
        return string.IsNullOrWhiteSpace(name) ? null : _models.GetValueOrDefault(name.Trim());
    }
}
