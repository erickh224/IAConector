using System.Collections.Concurrent;
using System.Security.Cryptography;
using IAConector.Abstractions.Chat;
using IAConector.Domain.Models;
using IAConector.Domain.Tools;

namespace IAConector.Application.Modules.Identity;

/// <summary>Lo que decide un botón de acceso, para qué owner y sobre qué estado de la persona se mostró.</summary>
public sealed record AccessButtonAction(Guid IdentityId, string Choice, string OwnerUserId, string Version, DateTimeOffset ExpiresAt);

/// <summary>
/// Botones de /acceso y del aviso de solicitud nueva. El callback_data solo lleva un id corto al azar; la acción queda
/// acá, en memoria, con vencimiento y con la versión del estado de la persona: si otro owner ya decidió, o si el bot se
/// reinició, el botón no hace nada y lo dice.
/// </summary>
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

    /// <summary>Los botones que cambian algo para esta persona: no ofrece el rol que ya tiene ni bloquear a quien ya está bloqueado.</summary>
    public IReadOnlyList<ChatButton> For(ChatIdentity identity, string ownerUserId, string? labelPrefix = null) {
        var version = VersionOf(identity);
        return Choices(identity)
            .Select(choice => new ChatButton(labelPrefix + Label(choice), Register(new AccessButtonAction(identity.Id, choice, ownerUserId, version, _timeProvider.GetUtcNow() + Lifetime))))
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

    /// <summary>Cambia cada vez que cambia lo que decide el acceso de la persona.</summary>
    public static string VersionOf(ChatIdentity identity) {
        return $"{identity.Status}|{identity.PrincipalId}|{identity.Principal?.Role}|{identity.Principal?.Status}";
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

    private static IEnumerable<string> Choices(ChatIdentity identity) {
        var active = identity.Status == ChatIdentityStatus.Active && identity.Principal?.Status == ChatPrincipalStatus.Active;
        var role = identity.Principal?.Role;
        if(!active || role != ChatRoles.Reader) {
            yield return Reader;
        }

        if(!active || role != ChatRoles.Operator) {
            yield return Operator;
        }

        if(identity.Status != ChatIdentityStatus.Blocked) {
            yield return Block;
        }
    }

    private static string? IdOf(string callbackData) {
        return callbackData.StartsWith(Prefix, StringComparison.Ordinal) ? callbackData[Prefix.Length..] : null;
    }
}
