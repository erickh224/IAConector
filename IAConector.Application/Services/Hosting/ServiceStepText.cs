namespace IAConector.Application.Services.Hosting;

public static class ServiceStepText {

    public const string DryRunPrefix = "[dry-run] ";

    private const string _indent = "    ";

    public static string Line(ServiceStep step, bool dryRun) {
        return $"{(dryRun ? DryRunPrefix : string.Empty)}{step.Description}{Detail(step)}";
    }

    public static IEnumerable<string> ContentLines(ServiceStep step) {
        return step is WriteFileStep write ? write.Content.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n').Select(line => _indent + line) : [];
    }

    private static string Detail(ServiceStep step) {
        return step switch {
            RunServiceStep run => $": {Command(run.FileName, run.Arguments)}",
            StartDetachedStep start => $": {Command(start.FileName, start.Arguments)}",
            WriteFileStep write => $": {write.FilePath}",
            _ => string.Empty
        };
    }

    private static string Command(string fileName, IReadOnlyList<string> arguments) {
        return string.Join(' ', new[] { fileName }.Concat(arguments).Select(Quote));
    }

    private static string Quote(string value) {
        return value.Length > 0 && !value.Contains(' ', StringComparison.Ordinal) ? value : $"\"{value}\"";
    }
}