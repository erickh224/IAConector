using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;

namespace IAConector.Tests.Desktop;

internal sealed class FakeSetupProgressStore : ISetupProgressStore {

    public static SetupProgress Complete => new(null, true, "MiConectorBot", ["Erick"], true, false, true, "Hermes", null, false);

    public SetupProgress Progress { get; set; } = SetupProgress.Empty;

    public SetupSaveResult SaveResult { get; set; } = new(true, null);

    public List<WorkspaceForm> Workspaces { get; } = [];

    public int PrivateChatChoices { get; private set; }

    public SetupProgress Read() => Progress;

    public SetupSaveResult SaveWorkspace(WorkspaceForm form) {
        Workspaces.Add(form);
        if(SaveResult.Saved) {
            Progress = Progress with { HasWorkspace = true, AssistantName = form.AssistantName };
        }

        return SaveResult;
    }

    public SetupSaveResult UsePrivateChatOnly() {
        PrivateChatChoices++;
        Progress = Progress with { PrivateChatOnly = true };
        return new SetupSaveResult(true, null);
    }

    public void Paired(string owner) {
        Progress = Progress with { Owners = [.. Progress.Owners, owner] };
    }
}

internal sealed class FakeToasts : IToastService {

    public List<(string Text, MessageSeverity Severity)> Shown { get; } = [];

    public void Show(string text, MessageSeverity severity = MessageSeverity.Success) {
        Shown.Add((text, severity));
    }
}

internal static class OnboardingSamples {

    public static SetupProgress WithBot => SetupProgress.Empty with { HasBotToken = true, BotUsername = "MiConectorBot" };

    public static SetupProgress WithOwner => WithBot with { Owners = ["Erick"] };

    public static SetupProgress WithGroup => WithOwner with { HasGroup = true };

    public static IReadOnlyList<SetupTool> ToolList(bool herdr, bool claude) => [
        herdr ? new SetupTool("herdr", "C:/bin/herdr.exe", "herdr: C:/bin/herdr.exe") : new SetupTool("herdr", null, "herdr: no lo encontré en el PATH. Instálalo desde https://herdr.dev: sin herdr el bot no ve tus sesiones."),
        claude ? new SetupTool("claude", "C:/bin/claude.exe", "claude: C:/bin/claude.exe") : new SetupTool("claude", null, "claude: no lo encontré en el PATH. Instala Claude Code e inicia sesión con «claude»: las sesiones de herdr lo necesitan.")
    ];
}
