using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Onboarding;

public sealed record ToolCheck(string Name, string Detail, ChecklistState State, string? HelpUrl) {

    public const string HerdrUrl = "https://herdr.dev";

    public bool HasHelp => HelpUrl != null;

    public static ToolCheck From(SetupTool tool) {
        var name = tool.Name == "claude" ? "Claude Code" : tool.Name;
        var prefix = tool.Name + ": ";
        var detail = tool.Summary.StartsWith(prefix, StringComparison.Ordinal) ? tool.Summary[prefix.Length..] : tool.Summary;
        return tool.Found
            ? new ToolCheck(name, detail, ChecklistState.Done, null)
            : new ToolCheck(name, Capitalize(detail), ChecklistState.Warning, tool.Name == "herdr" ? HerdrUrl : null);
    }

    private static string Capitalize(string text) {
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}

public sealed partial class WelcomeStepViewModel : OnboardingStepViewModel {

    private readonly IUserSetupService _setup;
    private readonly ILinkLauncher _links;

    internal WelcomeStepViewModel(OnboardingViewModel flow, IUserSetupService setup, ILinkLauncher links) : base(flow) {
        _setup = setup;
        _links = links;
    }

    public override OnboardingStep Kind => OnboardingStep.Welcome;

    public override string Title => "Conecta tus sesiones de Claude Code con Telegram";

    public override string Description => "Vas a crear tu bot, vincularte como dueño y conectar el grupo donde cada sesión tendrá su propio tema.";

    public override string PrimaryText => "Comenzar";

    public override bool AllowsBack => false;

    [ObservableProperty]
    public partial IReadOnlyList<ToolCheck> Tools { get; private set; } = [];

    [ObservableProperty]
    public partial bool ToolsMissing { get; private set; }

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    public string ToolsMissingNote => "El bot las usa en cuanto las instales. Sin herdr no ve tus sesiones y sin Claude Code no puede abrirlas.";

    public override Task EnterAsync() {
        Check();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Check() {
        try {
            var snapshot = _setup.Load();
            Tools = snapshot.Tools.Select(ToolCheck.From).ToList();
            ToolsMissing = Tools.Any(tool => tool.State != ChecklistState.Done);
            Problem = snapshot.LoadProblem;
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or InvalidOperationException) {
            Tools = [];
            ToolsMissing = false;
            Problem = $"No pude revisar las herramientas: {ex.Message}";
        }
    }

    [RelayCommand]
    private void OpenHelp(string? url) {
        if(url != null) {
            Problem = _links.Open(url);
        }
    }

    protected override Task RunPrimaryAsync() {
        return Flow.StepFinishedAsync(OnboardingStep.Welcome);
    }
}
