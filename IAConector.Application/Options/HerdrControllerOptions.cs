using System.Text.RegularExpressions;

namespace IAConector.Application.Options;

public sealed partial class HerdrControllerOptions {

    public bool Enabled { get; set; }

    public string Name { get; set; } = "controlador";

    public string Folder { get; set; } = string.Empty;

    public string WorkspaceId { get; set; } = string.Empty;

    public int CheckIntervalSeconds { get; set; } = 60;

    public bool AnswerPrivateChat { get; set; } = true;

    public static bool IsValidName(string? name) {
        return name != null && NamePattern().IsMatch(name.Trim());
    }

    [GeneratedRegex(@"^[\p{L}\p{Nd} _-]{1,30}$")]
    private static partial Regex NamePattern();
}
