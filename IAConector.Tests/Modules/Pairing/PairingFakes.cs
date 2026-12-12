using IAConector.Abstractions.Pairing;
using IAConector.Application.Modules.Pairing;

namespace IAConector.Tests.Modules.Pairing;

internal sealed class FakePairingApi : ITelegramPairingApi {

    public bool IsAvailable { get; set; } = true;

    public string? Username { get; set; } = "MiConectorBot";

    public Dictionary<long, TelegramPairingChat> Chats { get; } = [];

    public Dictionary<long, TelegramPairingRights> Rights { get; } = [];

    public List<(long ChatId, string Text)> Sent { get; } = [];

    public int ChatChecks { get; private set; }

    public Task<string?> GetBotUsernameAsync(CancellationToken cancellationToken = default) => Task.FromResult(Username);

    public Task<TelegramPairingChat?> GetChatAsync(long chatId, CancellationToken cancellationToken = default) {
        ChatChecks++;
        return Task.FromResult(Chats.TryGetValue(chatId, out var chat) ? chat : null);
    }

    public Task<TelegramPairingRights?> GetBotRightsAsync(long chatId, CancellationToken cancellationToken = default) {
        return Task.FromResult<TelegramPairingRights?>(Rights.TryGetValue(chatId, out var rights) ? rights : new TelegramPairingRights("member", false, false));
    }

    public Task SendTextAsync(long chatId, string text, CancellationToken cancellationToken = default) {
        Sent.Add((chatId, text));
        return Task.CompletedTask;
    }
}

internal sealed class RecordingConfigWriter : IPairingConfigWriter {

    public List<(long UserId, string? Name)> Owners { get; } = [];

    public List<long> ForumGroups { get; } = [];

    public Exception? Failure { get; set; }

    public void AddOwner(long telegramUserId, string? displayName) {
        if(Failure != null) {
            throw Failure;
        }

        Owners.Add((telegramUserId, displayName));
    }

    public void SetForumGroup(long chatId) {
        if(Failure != null) {
            throw Failure;
        }

        ForumGroups.Add(chatId);
    }
}
