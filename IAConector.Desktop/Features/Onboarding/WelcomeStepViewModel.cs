using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Onboarding;

public sealed record ToolCheck(string Tool, string Name, string Detail, ChecklistState State, string? HelpUrl, bool CanInstall) {

    public bool HasHelp => HelpUrl != null;

    public static ToolCheck From(SetupTool tool, Func<string, ToolInstallPlan?> plans) {
        var name = ToolInstallPlans.DisplayName(tool.Name);
        var prefix = tool.Name + ": ";
        var detail = tool.Summary.StartsWith(prefix, StringComparison.Ordinal) ? tool.Summary[prefix.Length..] : tool.Summary;
        return tool.Found
            ? new ToolCheck(tool.Name, name, detail, ChecklistState.Done, null, false)
            : new ToolCheck(tool.Name, name, Capitalize(detail), ChecklistState.Warning, ToolInstallPlans.DocsUrl(tool.Name), plans(tool.Name) != null);
    }

    private static string Capitalize(string text) {
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }
}

public sealed partial class WelcomeStepViewModel : OnboardingStepViewModel {

    private const int _outputLines = 6;
    private readonly IUserSetupService _setup;
    private readonly ILinkLauncher _links;
    private readonly IToolInstallRunner _installer;
    private readonly Func<string, ToolInstallPlan?> _plans;

    internal WelcomeStepViewModel(OnboardingViewModel flow, IUserSetupService setup, ILinkLauncher links, IToolInstallRunner installer, Func<string, ToolInstallPlan?> plans) : base(flow) {
        _setup = setup;
        _links = links;
        _installer = installer;
        _plans = plans;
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

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingInstall), nameof(PendingInstallTitle))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmInstallCommand))]
    public partial ToolInstallPlan? PendingInstall { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallingText))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmInstallCommand), nameof(AskInstallCommand))]
    public partial ToolInstallPlan? Installing { get; private set; }

    [ObservableProperty]
    public partial string? InstallDone { get; private set; }

    [ObservableProperty]
    public partial string? InstallProblem { get; private set; }

    public bool HasPendingInstall => PendingInstall != null;

    public bool IsInstalling => Installing != null;

    public string PendingInstallTitle => PendingInstall is { } plan ? $"¿Instalar {plan.DisplayName}?" : string.Empty;

    public string InstallingText => Installing is { } plan ? $"Instalando {plan.DisplayName}… puede tardar unos minutos." : string.Empty;

    public string ConsentNote => "Corre el instalador oficial con tu usuario, sin permisos de administrador. Descarga el programa de internet. Este es el comando exacto:";

    public string ToolsMissingNote => "El bot las usa en cuanto las instales. Sin herdr no ve tus sesiones y sin Claude Code no puede abrirlas.";

    public Task Installation { get; private set; } = Task.CompletedTask;

    public override Task EnterAsync() {
        Check();
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Check() {
        try {
            var snapshot = _setup.Load();
            Tools = snapshot.Tools.Select(tool => ToolCheck.From(tool, _plans)).ToList();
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

    [RelayCommand(CanExecute = nameof(CanAskInstall))]
    private void AskInstall(ToolCheck? tool) {
        if(tool == null || !tool.CanInstall) {
            return;
        }

        InstallDone = null;
        InstallProblem = null;
        PendingInstall = _plans(tool.Tool);
    }

    private bool CanAskInstall(ToolCheck? tool) => Installing == null;

    [RelayCommand]
    private async Task CopyInstallCommandAsync() {
        if(PendingInstall is { } plan) {
            InstallProblem = await _links.CopyAsync(plan.CommandLine);
        }
    }

    [RelayCommand]
    private void CancelInstall() {
        PendingInstall = null;
    }

    [RelayCommand(CanExecute = nameof(CanConfirmInstall))]
    private Task ConfirmInstallAsync() {
        Installation = InstallAsync(PendingInstall!);
        return Installation;
    }

    private bool CanConfirmInstall() => PendingInstall != null && Installing == null;

    private async Task InstallAsync(ToolInstallPlan plan) {
        PendingInstall = null;
        Installing = plan;
        OnPropertyChanged(nameof(IsInstalling));
        try {
            var result = await _installer.RunAsync(plan);
            Check();
            var found = Tools.Any(tool => tool.Tool == plan.Tool && tool.State == ChecklistState.Done);
            if(result.ExitCode != 0) {
                InstallProblem = $"La instalación de {plan.DisplayName} falló (código {result.ExitCode}). {LastLines(result.Output)}".Trim();
            }
            else if(!found) {
                InstallProblem = $"La instalación terminó, pero no encuentro {plan.DisplayName} en el PATH. Abre una terminal nueva y prueba «{plan.Tool} --version», o sigue las instrucciones oficiales: {plan.SourceUrl}";
            }
            else {
                InstallDone = plan.Tool == ToolInstallPlans.Claude
                    ? "Listo: Claude Code quedó instalado. Inicia sesión una vez con «claude» en una terminal."
                    : $"Listo: {plan.DisplayName} quedó instalado.";
            }
        } finally {
            Installing = null;
            OnPropertyChanged(nameof(IsInstalling));
        }
    }

    private static string LastLines(string output) {
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(" ", lines.TakeLast(_outputLines));
    }

    protected override Task RunPrimaryAsync() {
        return Flow.StepFinishedAsync(OnboardingStep.Welcome);
    }
}