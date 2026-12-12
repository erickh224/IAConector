using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace IAConector.Application.Modules.ChatCommands;

public sealed record ChatCommandButtonAction(string Kind, string ConversationId, string UserId, string TerminalId, string SessionName, string? Value = null);

public sealed class ChatCommandButtons {

    public const string Prefix = "cc:";
    public const string Clear = "clear";
    public const string CancelClear = "cancel-clear";
    public const string Skill = "skill";
    public const int MaxRemembered = 1000;

    private readonly ConcurrentDictionary<string, ChatCommandButtonAction> _actions = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _order = new();

    public string Register(ChatCommandButtonAction action) {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        _actions[id] = action;
        _order.Enqueue(id);
        while(_order.Count > MaxRemembered && _order.TryDequeue(out var oldest)) {
            _actions.TryRemove(oldest, out _);
        }

        return Prefix + id;
    }

    public ChatCommandButtonAction? Find(string callbackData) {
        return IdOf(callbackData) is { } id && _actions.TryGetValue(id, out var action) ? action : null;
    }

    public void Forget(string callbackData) {
        if(IdOf(callbackData) is { } id) {
            _actions.TryRemove(id, out _);
        }
    }

    private static string? IdOf(string callbackData) {
        return callbackData.StartsWith(Prefix, StringComparison.Ordinal) ? callbackData[Prefix.Length..] : null;
    }
}
