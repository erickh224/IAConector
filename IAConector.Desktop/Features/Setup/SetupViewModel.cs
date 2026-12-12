using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Application.Services.Hosting;
using IAConector.Desktop.Services;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Desktop.Features.Setup;

public sealed partial class SetupViewModel : ObservableObject {

    private readonly IUserSetupService _setup;
    private readonly IBotServiceController _controller;
    private TelegramSetupChat? _foundForum;
    private long? _foundOwnerId;
    private string? _foundOwnerName;
    private UserConfigWritableSessions? _savedWritable;

    public SetupViewModel(IUserSetupService setup, IBotServiceController controller) {
        _setup = setup;
        _controller = controller;
    }

    public event EventHandler? ConfigurationSaved;

    [ObservableProperty]
    public partial string ConfigPath { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? LoadProblem { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<string> Tools { get; private set; } = [];

    [ObservableProperty]
    public partial string? ToolsNote { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AskForToken))]
    public partial bool HasSavedBot { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AskForToken))]
    public partial bool UseAnotherBot { get; set; }

    public bool AskForToken => !HasSavedBot || UseAnotherBot;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ValidateTokenCommand))]
    public partial string Token { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? BotMessage { get; private set; }

    [ObservableProperty]
    public partial bool BotFailed { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BotReady))]
    [NotifyCanExecuteChangedFor(nameof(SearchChatsCommand), nameof(SaveCommand))]
    public partial string? BotUsername { get; private set; }

    public bool BotReady => BotUsername != null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SearchChatsCommand), nameof(ValidateTokenCommand), nameof(KeepSavedBotCommand), nameof(SaveCommand))]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    public partial string? ChatInstructions { get; private set; }

    [ObservableProperty]
    public partial string? ChatMessage { get; private set; }

    [ObservableProperty]
    public partial bool ChatQuestionPending { get; private set; }

    [ObservableProperty]
    public partial bool NeedsOwnerId { get; private set; }

    [ObservableProperty]
    public partial string OwnerIdText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial string? ChosenChat { get; private set; }

    [ObservableProperty]
    public partial string Folder { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WritableSessions { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string WritableHint { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AssistantName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AnthropicKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string AnthropicHint { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? SaveMessage { get; private set; }

    [ObservableProperty]
    public partial bool SaveFailed { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestartBotCommand))]
    public partial bool Saved { get; private set; }

    public long? ChosenOwnerId { get; private set; }

    public string? ChosenOwnerName { get; private set; }

    public long? ChosenForumChatId { get; private set; }

    public void Resume() {
        if(BotReady || Busy) {
            return;
        }

        Load();
    }

    public void Load() {
        var snapshot = _setup.Load();
        ConfigPath = snapshot.ConfigPath;
        LoadProblem = snapshot.LoadProblem;
        Tools = snapshot.Tools.Select(t => t.Summary).ToList();
        ToolsNote = snapshot.Tools.Any(t => !t.Found) ? UserConfigSetupInput.ToolsMissingNote : null;
        HasSavedBot = snapshot.HasSavedToken;
        UseAnotherBot = false;
        Token = string.Empty;
        AnthropicKey = string.Empty;
        BotUsername = null;
        BotMessage = null;
        Folder = snapshot.SuggestedFolder;
        _savedWritable = snapshot.SavedWritableSessions;
        WritableSessions = string.Empty;
        WritableHint = _savedWritable == null
            ? "Vacío: ninguna por ahora. *: todas. O los nombres de pestaña separados por coma."
            : $"Vacío: mantener las de ahora ({UserConfigSetupInput.DescribeWritableSessions(_savedWritable)}). -: ninguna. *: todas. O los nombres de pestaña separados por coma.";
        AssistantName = snapshot.SuggestedAssistantName;
        AnthropicHint = snapshot.HasAnthropicKey ? "Vacío: mantener la llave actual." : "Vacío: sin llave por ahora.";
        ResetChat();
        Saved = false;
        SaveMessage = null;
    }

    [RelayCommand(CanExecute = nameof(CanKeepSavedBot))]
    private async Task KeepSavedBotAsync() {
        await CheckBotAsync(() => _setup.UseSavedBotAsync());
    }

    private bool CanKeepSavedBot() => !Busy && HasSavedBot;

    [RelayCommand(CanExecute = nameof(CanValidateToken))]
    private async Task ValidateTokenAsync() {
        var typed = Token;
        Token = string.Empty;
        await CheckBotAsync(() => _setup.UseNewBotAsync(typed));
    }

    private bool CanValidateToken() => !Busy && !string.IsNullOrWhiteSpace(Token);

    [RelayCommand(CanExecute = nameof(CanSearchChats))]
    private async Task SearchChatsAsync() {
        Busy = true;
        ChatQuestionPending = false;
        NeedsOwnerId = false;
        ChosenChat = null;
        ChatMessage = "Buscando tu mensaje… (hasta un minuto)";
        try {
            var result = await _setup.SearchChatsAsync();
            ShowDetection(result);
        } finally {
            Busy = false;
        }
    }

    private bool CanSearchChats() => !Busy && BotReady;

    [RelayCommand]
    private void AcceptChat() {
        long ownerId;
        if(_foundOwnerId is { } detected) {
            ownerId = detected;
        } else if(long.TryParse(OwnerIdText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var typed) && typed > 0) {
            ownerId = typed;
        } else {
            ChatMessage = "Tu id de usuario tiene que ser un número (te lo da @userinfobot).";
            return;
        }

        ChosenOwnerId = ownerId;
        ChosenOwnerName = _foundOwnerName;
        ChosenForumChatId = _foundForum?.ChatId;
        ChatQuestionPending = false;
        NeedsOwnerId = false;
        ChosenChat = _foundForum != null
            ? $"Grupo «{_foundForum.Title}» ({_foundForum.ChatId}), tú como {Who(ownerId)}."
            : $"Solo el chat privado, tú como {Who(ownerId)}.";
        ChatMessage = null;
    }

    [RelayCommand]
    private void RejectChat() {
        _setup.ForgetSeenMessages();
        ResetChat();
        ChatMessage = "Escribe de nuevo en el grupo y busca otra vez.";
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync() {
        if(ChosenOwnerId is not { } owner) {
            return;
        }

        Busy = true;
        try {
            var anthropicKey = AnthropicKey;
            var result = await _setup.SaveAsync(new SetupForm(owner, ChosenOwnerName, ChosenForumChatId, Folder, WritableSessions, AssistantName, anthropicKey));
            if(!result.Saved) {
                SaveFailed = true;
                SaveMessage = result.Problem;
                return;
            }

            AnthropicKey = string.Empty;
            BotUsername = null;
            SaveFailed = false;
            SaveMessage = $"Listo: guardé la configuración en {ConfigPath}. El bot la lee al arrancar: reinícialo para usarla.";
            Saved = true;
            ConfigurationSaved?.Invoke(this, EventArgs.Empty);
        } finally {
            Busy = false;
        }
    }

    private bool CanSave() => !Busy && BotReady && ChosenChat != null;

    [RelayCommand(CanExecute = nameof(Saved))]
    private async Task RestartBotAsync() {
        Busy = true;
        try {
            var result = await _controller.RunAsync(ServiceAction.Restart);
            SaveFailed = !result.Succeeded;
            SaveMessage = result.Message;
        } finally {
            Busy = false;
        }
    }

    private async Task CheckBotAsync(Func<Task<TelegramTokenCheck>> check) {
        Busy = true;
        BotMessage = "Validando con Telegram…";
        BotFailed = false;
        try {
            var result = await check();
            if(result.Bot is { } bot) {
                BotUsername = bot.Username;
                BotMessage = $"Listo: el bot es @{bot.Username}.";
                ResetChat();
                ChatInstructions = string.Join(Environment.NewLine,
                    $"a. Crea un grupo en Telegram y agrega a @{bot.Username}.",
                    "b. En la configuración del grupo activa «Temas».",
                    $"c. Haz a @{bot.Username} administrador con el permiso «Gestionar temas».",
                    "d. Escribe cualquier mensaje en el grupo y presiona «Buscar mi mensaje».",
                    $"Si por ahora prefieres solo el chat privado, escríbele directo a @{bot.Username}.");
                return;
            }

            BotUsername = null;
            BotFailed = true;
            BotMessage = result.Problem;
        } finally {
            Busy = false;
        }
    }

    private void ShowDetection(TelegramChatSearchResult result) {
        if(result.Detection is not { } detection) {
            ChatMessage = result.Problem;
            return;
        }

        if(detection.ForumGroup is { } forum) {
            _foundForum = forum;
            _foundOwnerId = detection.OwnerUserId;
            _foundOwnerName = detection.OwnerName;
            NeedsOwnerId = detection.OwnerUserId == null;
            ChatQuestionPending = true;
            ChatMessage = NeedsOwnerId
                ? $"Encontré el grupo «{forum.Title}» ({forum.ChatId}), pero no pude leer tu id de usuario (¿escribiste como administrador anónimo?). Escríbelo y confirma."
                : $"Encontré el grupo «{forum.Title}» ({forum.ChatId}) y a ti como {Who(detection.OwnerUserId!.Value, detection.OwnerName)}. ¿Es correcto?";
            return;
        }

        if(detection.GroupWithoutTopics is { } plain) {
            ChatMessage = $"El grupo «{plain.Title}» todavía no tiene los temas activados: actívalos en su configuración y busca de nuevo.";
            return;
        }

        if(detection.PrivateMessageSeen && detection.OwnerUserId is { } privateOwner) {
            _foundForum = null;
            _foundOwnerId = privateOwner;
            _foundOwnerName = detection.OwnerName;
            ChatQuestionPending = true;
            ChatMessage = $"Solo vi tu mensaje en el chat privado ({detection.OwnerName ?? "sin nombre"}, {privateOwner}). ¿Sigues solo con el chat privado, sin grupo?";
            return;
        }

        ChatMessage = $"No llegó ningún mensaje. Revisa que @{BotUsername} esté en el grupo y sea administrador; si no lo es, menciónalo en el mensaje (@{BotUsername} hola) para que lo reciba.";
    }

    private void ResetChat() {
        _foundForum = null;
        _foundOwnerId = null;
        _foundOwnerName = null;
        ChosenOwnerId = null;
        ChosenOwnerName = null;
        ChosenForumChatId = null;
        ChosenChat = null;
        ChatQuestionPending = false;
        NeedsOwnerId = false;
        OwnerIdText = string.Empty;
        ChatMessage = null;
    }

    private string Who(long ownerId, string? name = null) {
        var display = name ?? _foundOwnerName;
        return display is { Length: > 0 } ? $"{display} ({ownerId})" : ownerId.ToString(CultureInfo.InvariantCulture);
    }
}