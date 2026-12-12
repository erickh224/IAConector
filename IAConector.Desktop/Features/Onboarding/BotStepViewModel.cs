using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Application.Modules.Pairing;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Desktop.Features.Onboarding;

public sealed partial class BotStepViewModel : OnboardingStepViewModel {

    public const string TokenShapeProblem = "Ese texto no parece un token: debería verse como 123456:ABC…";

    private readonly IUserSetupService _setup;
    private readonly ILinkLauncher _links;
    private readonly IToastService _toasts;

    internal BotStepViewModel(OnboardingViewModel flow, IUserSetupService setup, ILinkLauncher links, IToastService toasts) : base(flow) {
        _setup = setup;
        _links = links;
        _toasts = toasts;
    }

    public override OnboardingStep Kind => OnboardingStep.Bot;

    public override string Title => "Crea tu bot de Telegram";

    public override string Description => "IAConector te habla a través de un bot propio. @BotFather, el bot oficial de Telegram, lo crea en un minuto.";

    public override string PrimaryText => IsValidated || KeepsSavedBot ? "Continuar" : "Validar token";

    public string BotFatherUrl => PairingText.BotFatherUrl;

    public bool HasSavedBot => Flow.Progress.HasBotToken;

    public string SavedBotName => Flow.Progress.BotUsername is { Length: > 0 } name ? $"@{name}" : "el bot guardado";

    public string KeepSavedBotText => $"Seguir con {SavedBotName}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeepsSavedBot), nameof(AsksForToken), nameof(UseAnotherBot))]
    public partial bool UseSavedBot { get; set; }

    public bool UseAnotherBot {
        get => !UseSavedBot;
        set => UseSavedBot = !value;
    }

    public bool KeepsSavedBot => HasSavedBot && UseSavedBot && !IsValidated;

    public bool AsksForToken => !IsValidated && !KeepsSavedBot;

    public bool ShowsSavedChoice => HasSavedBot && !IsValidated;

    [ObservableProperty]
    public partial string Token { get; set; } = string.Empty;

    [ObservableProperty]
    public partial FieldValidation TokenValidation { get; private set; }

    [ObservableProperty]
    public partial string? TokenMessage { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsValidated), nameof(KeepsSavedBot), nameof(AsksForToken), nameof(ValidatedText), nameof(ShowsSavedChoice))]
    public partial string? ValidatedUsername { get; private set; }

    public bool IsValidated => ValidatedUsername != null;

    public string? ValidatedText => ValidatedUsername is { } name ? $"@{name} está listo" : null;

    [ObservableProperty]
    public partial string? Problem { get; private set; }

    [ObservableProperty]
    public partial string? BusyText { get; private set; }

    public static bool LooksLikeToken(string? text) {
        return TelegramSetupDetector.LooksLikeBotToken(text);
    }

    public void Reset() {
        ValidatedUsername = null;
        Token = string.Empty;
        TokenValidation = FieldValidation.None;
        TokenMessage = null;
        Problem = null;
        UseSavedBot = HasSavedBot;
    }

    public override Task EnterAsync() {
        OnPropertyChanged(nameof(HasSavedBot));
        OnPropertyChanged(nameof(SavedBotName));
        OnPropertyChanged(nameof(KeepSavedBotText));
        OnPropertyChanged(nameof(ShowsSavedChoice));
        if(!IsValidated && !HasSavedBot) {
            UseSavedBot = false;
        }

        RefreshChrome();
        return Task.CompletedTask;
    }

    partial void OnUseSavedBotChanged(bool value) {
        Problem = null;
        RefreshChrome();
    }

    partial void OnTokenChanged(string value) {
        Problem = null;
        if(string.IsNullOrWhiteSpace(value)) {
            TokenValidation = FieldValidation.None;
            TokenMessage = null;
        } else if(!LooksLikeToken(value)) {
            TokenValidation = FieldValidation.Invalid;
            TokenMessage = TokenShapeProblem;
        } else {
            TokenValidation = FieldValidation.None;
            TokenMessage = null;
        }

        RefreshChrome();
    }

    partial void OnValidatedUsernameChanged(string? value) {
        RefreshChrome();
    }

    [RelayCommand]
    private void OpenBotFather() {
        Problem = _links.Open(BotFatherUrl);
    }

    [RelayCommand]
    private async Task CopyBotFatherAsync() {
        var problem = await _links.CopyAsync(BotFatherUrl);
        _toasts.Show(problem ?? "Enlace copiado", problem == null ? MessageSeverity.Success : MessageSeverity.Error);
    }

    [RelayCommand]
    private void UseAnotherToken() {
        ValidatedUsername = null;
        Flow.PendingBotSave = false;
        UseSavedBot = false;
        Token = string.Empty;
    }

    protected override bool CanRunPrimary() {
        return !IsBusy && (IsValidated || KeepsSavedBot || LooksLikeToken(Token));
    }

    protected override async Task RunPrimaryAsync() {
        if(IsValidated) {
            await Flow.StepFinishedAsync(OnboardingStep.Bot);
            return;
        }

        if(KeepsSavedBot) {
            if(await CheckAsync(_setup.UseSavedBotAsync, $"Revisando {SavedBotName} con Telegram…", null)) {
                Flow.PendingBotSave = false;
                await Flow.StepFinishedAsync(OnboardingStep.Bot);
            }

            return;
        }

        var typed = Token;
        Token = string.Empty;
        if(await CheckAsync(token => _setup.UseNewBotAsync(typed, token), "Validando con Telegram…", typed)) {
            Flow.PendingBotSave = true;
        }
    }

    private async Task<bool> CheckAsync(Func<CancellationToken, Task<TelegramTokenCheck>> check, string busyText, string? typed) {
        IsBusy = true;
        BusyText = busyText;
        Problem = null;
        try {
            var result = await check(CancellationToken.None);
            if(result.Bot is { } bot) {
                ValidatedUsername = bot.Username;
                return true;
            }

            if(typed != null) {
                Token = typed;
                TokenValidation = FieldValidation.Invalid;
                TokenMessage = result.Problem;
            } else {
                Problem = result.Problem;
            }

            return false;
        } finally {
            IsBusy = false;
            BusyText = null;
        }
    }
}
