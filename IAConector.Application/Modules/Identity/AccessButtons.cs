using System.Collections.Concurrent;
using System.Security.Cryptography;
using IAConector.Abstractions.Chat;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.Identity;

public sealed record AccessButtonAction(Guid IdentityId, string Choice, string OwnerUserId, string Version, DateTimeOffset ExpiresAt, bool InList);

public sealed class AccessButtons {

    public const string Prefix = "ac:";
    public const string Reader = "reader";
    public const string Operator = "operator";
    public const string Block = "block";
    public const int MaxRemembered = 500;

    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    private readonly ConcurrentDictionary<string, AccessButtonAction> _actions = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<string> _order = new();
    private readonly TimeProvider _timeProvider;

    public AccessButtons(TimeProvider timeProvider) {
        _timeProvider = timeProvider;
    }

    public IReadOnlyList<ChatButton> For(ChatIdentity identity, string ownerUserId, int? listNumber = null) {
        return For(AccessPerson.From(identity, isConfiguredOwner: false), ownerUserId, listNumber);
    }

    public IReadOnlyList<ChatButton> For(AccessPerson person, string ownerUserId, int? listNumber = null) {
        var labelPrefix = listNumber is { } number ? $"{number} · " : "";
        return Choices(person)
            .Select(choice => new ChatButton(labelPrefix + Label(choice), Register(new AccessButtonAction(person.Id, choice, ownerUserId, person.Version, _timeProvider.GetUtcNow() + Lifetime, listNumber != null))))
            .ToList();
    }

    public AccessButtonAction? Find(string callbackData) {
        if(IdOf(callbackData) is not { } id || !_actions.TryGetValue(id, out var action)) {
            return null;
        }

        if(action.ExpiresAt > _timeProvider.GetUtcNow()) {
            return action;
        }

        _actions.TryRemove(id, out _);
        return null;
    }

    public void Forget(string callbackData) {
        if(IdOf(callbackData) is { } id) {
            _actions.TryRemove(id, out _);
        }
    }

    public static string Label(string choice) {
        return choice switch {
            Reader => "Lector",
            Operator => "Operador",
            _ => "Bloquear"
        };
    }

    private string Register(AccessButtonAction action) {
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        _actions[id] = action;
        _order.Enqueue(id);
        while(_order.Count > MaxRemembered && _order.TryDequeue(out var oldest)) {
            _actions.TryRemove(oldest, out _);
        }

        return Prefix + id;
    }

    private static IEnumerable<string> Choices(AccessPerson person) {
        var active = person.State == AccessStates.Active;
        if(!active || person.Role != ChatRoles.Reader) {
            yield return Reader;
        }

        if(!active || person.Role != ChatRoles.Operator) {
            yield return Operator;
        }

        if(person.State != AccessStates.Blocked) {
            yield return Block;
        }
    }

    private static string? IdOf(string callbackData) {
        return callbackData.StartsWith(Prefix, StringComparison.Ordinal) ? callbackData[Prefix.Length..] : null;
    }
}
