using System.Text.Json.Nodes;
using IAConector.Application.Services.Hosting;
using IAConector.Infra.Telegram.Setup;

namespace IAConector.Desktop.Services;

public sealed record SetupSnapshot(
    string ConfigPath,
    string? LoadProblem,
    bool HasSavedToken,
    bool HasAnthropicKey,
    string SuggestedFolder,
    UserConfigWritableSessions? SavedWritableSessions,
    string SuggestedAssistantName,
    IReadOnlyList<SetupTool> Tools);

public sealed record SetupForm(
    long OwnerUserId,
    string? OwnerName,
    long? ForumChatId,
    string Folder,
    string WritableSessions,
    string AssistantName,
    string? AnthropicKey);

public sealed record SetupSaveResult(bool Saved, string? Problem);

public interface IUserSetupService {
    SetupSnapshot Load();

    Task<TelegramTokenCheck> UseSavedBotAsync(CancellationToken cancellationToken = default);

    Task<TelegramTokenCheck> UseNewBotAsync(string token, CancellationToken cancellationToken = default);

    Task<TelegramChatSearchResult> SearchChatsAsync(CancellationToken cancellationToken = default);

    void ForgetSeenMessages();

    Task<SetupSaveResult> SaveAsync(SetupForm form, CancellationToken cancellationToken = default);

    Task<SetupSaveResult> SaveBotAsync(CancellationToken cancellationToken = default);

    Task<SetupSaveResult> SaveWorkspaceAsync(string folder, string assistantName, CancellationToken cancellationToken = default);
}

internal sealed class UserSetupService : IUserSetupService {

    private readonly TelegramSetupClient _telegram;
    private readonly Func<string> _configPath;
    private readonly Func<IReadOnlyList<SetupTool>> _locateTools;
    private string? _token;
    private TelegramBotIdentity? _bot;
    private TelegramChatSearch? _search;

    public UserSetupService(TelegramSetupClient telegram) : this(telegram, UserConfigFile.ResolvePath, UserConfigSetupInput.LocateTools) {
    }

    internal UserSetupService(TelegramSetupClient telegram, Func<string> configPath, Func<IReadOnlyList<SetupTool>> locateTools) {
        _telegram = telegram;
        _configPath = configPath;
        _locateTools = locateTools;
    }

    public SetupSnapshot Load() {
        var path = _configPath();
        var tools = _locateTools();
        JsonObject config;
        try {
            config = UserConfigFile.Load(path);
        } catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException) {
            return new SetupSnapshot(path, $"No pude leer la configuración actual: {ex.Message}. Corrígela o bórrala y vuelve a abrir esta pantalla.",
                false, false, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), null, UserConfigSetupInput.DefaultAssistantName, tools);
        }

        return new SetupSnapshot(
            path,
            null,
            UserConfigSetup.SavedValue(config, "Telegram", "BotToken") != null,
            UserConfigSetup.SavedValue(config, "Anthropic", "ApiKey") != null,
            UserConfigSetupInput.SuggestedAllowedRoot(config),
            UserConfigSetup.SavedWritableSessions(config),
            UserConfigSetupInput.SuggestedAssistantName(config),
            tools);
    }

    public async Task<TelegramTokenCheck> UseSavedBotAsync(CancellationToken cancellationToken = default) {
        string? saved;
        try {
            saved = UserConfigSetup.SavedValue(UserConfigFile.Load(_configPath()), "Telegram", "BotToken");
        } catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException) {
            return new TelegramTokenCheck(null, $"No pude leer la configuración actual: {ex.Message}");
        }

        if(saved == null) {
            return new TelegramTokenCheck(null, "No hay un bot guardado en la configuración.");
        }

        return Remember(saved, await _telegram.CheckTokenAsync(saved, cancellationToken));
    }

    public async Task<TelegramTokenCheck> UseNewBotAsync(string token, CancellationToken cancellationToken = default) {
        var trimmed = token.Trim();
        return Remember(trimmed, await _telegram.CheckTokenAsync(trimmed, cancellationToken));
    }

    public Task<TelegramChatSearchResult> SearchChatsAsync(CancellationToken cancellationToken = default) {
        if(_search == null) {
            return Task.FromResult(new TelegramChatSearchResult(null, "Primero valida el bot."));
        }

        return _search.SearchAsync(null, cancellationToken);
    }

    public void ForgetSeenMessages() {
        _search?.Forget();
    }

    public async Task<SetupSaveResult> SaveAsync(SetupForm form, CancellationToken cancellationToken = default) {
        if(_token == null || _bot == null || _search == null) {
            return new SetupSaveResult(false, "Primero valida el bot.");
        }

        var path = _configPath();
        JsonObject config;
        try {
            config = UserConfigFile.Load(path);
        } catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException) {
            return new SetupSaveResult(false, $"No pude leer la configuración actual: {ex.Message}");
        }

        var folder = UserConfigSetupInput.ChooseAllowedRoot(form.Folder, UserConfigSetupInput.SuggestedAllowedRoot(config));
        if(folder.Path is not { } allowedRoot) {
            return new SetupSaveResult(false, folder.Problem);
        }

        var assistant = UserConfigSetupInput.ChooseAssistantName(form.AssistantName, UserConfigSetupInput.SuggestedAssistantName(config));
        if(!assistant.Ok) {
            return new SetupSaveResult(false, assistant.Problem);
        }

        var writable = UserConfigSetupInput.ChooseWritableSessions(form.WritableSessions, UserConfigSetup.SavedWritableSessions(config));
        var tools = _locateTools();
        var answers = new UserConfigSetupAnswers(
            _token,
            _bot.Username,
            form.OwnerUserId,
            form.OwnerName,
            form.ForumChatId,
            allowedRoot,
            writable.Names,
            tools.FirstOrDefault(t => t.Name == "herdr")?.Path,
            tools.FirstOrDefault(t => t.Name == "claude")?.Path,
            UserConfigSetupInput.ChooseAnthropicKey(form.AnthropicKey),
            writable.Keep,
            assistant.Name);
        try {
            UserConfigFile.Save(path, UserConfigSetup.Apply(config, answers));
        } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) {
            return new SetupSaveResult(false, $"No pude guardar la configuración en {path}: {ex.Message}");
        }

        await _search.AcknowledgeAsync(cancellationToken);
        _token = null;
        _bot = null;
        _search = null;
        return new SetupSaveResult(true, null);
    }

    public Task<SetupSaveResult> SaveBotAsync(CancellationToken cancellationToken = default) {
        if(_token == null || _bot == null) {
            return Task.FromResult(new SetupSaveResult(false, "Primero valida el bot."));
        }

        var token = _token;
        var username = _bot.Username;
        return Task.FromResult(Change(config => UserConfigSetup.ApplyBot(config, token, username)));
    }

    public Task<SetupSaveResult> SaveWorkspaceAsync(string folder, string assistantName, CancellationToken cancellationToken = default) {
        var path = _configPath();
        JsonObject current;
        try {
            current = UserConfigFile.Load(path);
        } catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException) {
            return Task.FromResult(new SetupSaveResult(false, $"No pude leer la configuración actual: {ex.Message}"));
        }

        var chosenFolder = UserConfigSetupInput.ChooseAllowedRoot(folder, UserConfigSetupInput.SuggestedAllowedRoot(current));
        if(chosenFolder.Path is not { } allowedRoot) {
            return Task.FromResult(new SetupSaveResult(false, chosenFolder.Problem));
        }

        var assistant = UserConfigSetupInput.ChooseAssistantName(assistantName, UserConfigSetupInput.SuggestedAssistantName(current));
        if(!assistant.Ok) {
            return Task.FromResult(new SetupSaveResult(false, assistant.Problem));
        }

        var tools = _locateTools();
        var workspace = new UserConfigWorkspace(
            allowedRoot,
            [],
            tools.FirstOrDefault(t => t.Name == "herdr")?.Path,
            tools.FirstOrDefault(t => t.Name == "claude")?.Path,
            true,
            assistant.Name);
        return Task.FromResult(Change(config => UserConfigSetup.ApplyWorkspace(config, workspace)));
    }

    private SetupSaveResult Change(Action<JsonObject> change) {
        var path = _configPath();
        try {
            var config = UserConfigFile.Load(path);
            change(config);
            UserConfigFile.Save(path, config);
            return new SetupSaveResult(true, null);
        } catch(Exception ex) when(ex is InvalidDataException or IOException or UnauthorizedAccessException) {
            return new SetupSaveResult(false, $"No pude guardar la configuración en {path}: {ex.Message}");
        }
    }

    private TelegramTokenCheck Remember(string token, TelegramTokenCheck check) {
        if(check.Bot != null) {
            _token = token;
            _bot = check.Bot;
            _search = new TelegramChatSearch(_telegram, token);
        }

        return check;
    }
}