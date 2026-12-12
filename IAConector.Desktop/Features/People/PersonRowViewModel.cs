using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Services;
using IAConector.Domain.Tools;

namespace IAConector.Desktop.Features.People;

public sealed partial class PersonRowViewModel {

    private readonly Func<PersonRowViewModel, AccessAction, string?, Task> _change;

    public PersonRowViewModel(AccessPersonInfo person, DateTimeOffset now, Func<PersonRowViewModel, AccessAction, string?, Task> change) {
        Person = person;
        _change = change;
        Meta = string.Join(" · ", new[] { Username, person.Channel, SeenText(person, now) }.Where(part => !string.IsNullOrEmpty(part)));
    }

    public AccessPersonInfo Person { get; }

    public string Name => string.IsNullOrWhiteSpace(Person.Name) ? "Sin nombre" : Person.Name.Trim();

    public string Username => string.IsNullOrWhiteSpace(Person.Username) ? string.Empty : $"@{Person.Username}";

    public string Meta { get; }

    public bool IsOwner => Person.IsOwner;

    public bool IsPending => !IsOwner && Person.State == AccessStates.Pending;

    public bool IsActive => !IsOwner && Person.State == AccessStates.Active;

    public bool IsBlocked => !IsOwner && Person.State == AccessStates.Blocked;

    public string State => IsOwner ? "Dueño" : StateName(Person.State);

    public StatusKind StateKind => Person.State switch {
        AccessStates.Active => StatusKind.Ok,
        AccessStates.Blocked => StatusKind.Neutral,
        _ => StatusKind.Warning
    };

    public string StateIconKey => Person.State switch {
        AccessStates.Active => "Icon.CheckmarkCircleFilled",
        AccessStates.Blocked => "Icon.LockClosedFilled",
        _ => "Icon.WarningFilled"
    };

    public string? Role => Person.Role switch {
        ChatRoles.Reader => "Lector",
        ChatRoles.Operator => "Operador",
        _ => null
    };

    public bool ShowsRole => !IsOwner && !IsPending && Role != null;

    public bool CanApprove => IsPending;

    public bool CanMakeReader => IsActive && Person.Role == ChatRoles.Operator;

    public bool CanMakeOperator => IsActive && Person.Role == ChatRoles.Reader;

    public bool CanBlock => !IsOwner && Person.State != AccessStates.Blocked;

    public bool CanUnblock => IsBlocked;

    public bool HasMenu => IsActive;

    public bool HasCompactMenu => !IsOwner;

    public string MenuName => $"Más acciones para {Name}";

    [RelayCommand]
    private Task ApproveAsReaderAsync() => _change(this, AccessAction.Approve, ChatRoles.Reader);

    [RelayCommand]
    private Task ApproveAsOperatorAsync() => _change(this, AccessAction.Approve, ChatRoles.Operator);

    [RelayCommand]
    private Task MakeReaderAsync() => _change(this, AccessAction.ChangeRole, ChatRoles.Reader);

    [RelayCommand]
    private Task MakeOperatorAsync() => _change(this, AccessAction.ChangeRole, ChatRoles.Operator);

    [RelayCommand]
    private Task BlockAsync() => _change(this, AccessAction.Block, null);

    [RelayCommand]
    private Task UnblockAsync() => _change(this, AccessAction.Unblock, null);

    public static string StateName(string state) {
        return state switch {
            AccessStates.Active => "Activa",
            AccessStates.Blocked => "Bloqueada",
            _ => "Pendiente"
        };
    }

    private static string SeenText(AccessPersonInfo person, DateTimeOffset now) {
        if(person.IsOwner && person.LastSeenAt == null) {
            return "desde la configuración";
        }

        return person.LastSeenAt is { } at
            ? $"visto {RelativeTime.Ago(new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc)), now)}"
            : "sin actividad todavía";
    }
}
