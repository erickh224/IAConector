namespace Maxxa.Infra.Documents.Options;

public sealed class LocalKnowledgeOptions {
    public const string SectionName = "LocalKnowledge";

    public bool Enabled { get; set; }

    public string RootPath { get; set; } = @"C:\Users\eesaa_maxxa\Downloads\IA-test";

    public int MaxListEntries { get; set; } = 200;

    public int MaxSearchResults { get; set; } = 40;

    public int MaxReadChars { get; set; } = 80_000;

    public long MaxFileSizeBytes { get; set; } = 2 * 1024 * 1024;

    public long MaxSendFileSizeBytes { get; set; } = 20 * 1024 * 1024;

    public int MaxSendFilesPerTurn { get; set; } = 5;

    public int MaxToolRounds { get; set; } = 6;

    public bool PlaybookEnabled { get; set; } = true;

    public string PlaybookFolderName { get; set; } = "_guion";

    public string ManifestFileName { get; set; } = "MANIFEST.md";

    public int MaxPlaybookChars { get; set; } = 40_000;

    public bool HidePlaybookFromTools { get; set; } = true;

    public string[] TextExtensions { get; set; } = [
        ".txt", ".md", ".markdown", ".csv", ".json", ".xml", ".yml", ".yaml",
        ".log", ".cs", ".py", ".js", ".ts", ".sql", ".html", ".css", ".ini", ".cfg"
    ];
}
