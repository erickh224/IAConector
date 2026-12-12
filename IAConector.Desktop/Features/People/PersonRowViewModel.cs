using System.Globalization;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Desktop.Services;
using IAConector.Domain.Tools;

namespace IAConector.Desktop.Features.People;

public sealed partial class PersonRowViewModel {

    private readonly Func<PersonRowViewModel, AccessAction, string?, Task> _change;

    public PersonRowViewModel(AccessPersonInfo person, Func<PersonRowViewModel, AccessAction, string?, Task> change) {
        Person = person;
        _change = change;
    }

    public AccessPersonInfo Person { get; }

    public string Name => string.IsNullOrWhiteSpace(Person.Name) ? "Sin nombre" : Person.Name.Trim();

    public string Username => string.IsNullOrWhiteSpace(Person.Username) ? string.Empty : $"@{Person.Username}";

    public string Channel => $"{Person.Channel} · {Person.ExternalUserId}";

    public string Role => Person.IsOwner ? "owner" : LocalAdminText.RoleName(Person.Role);

    public string State => LocalAdminText.StateName(Person.State);

    public string LastSeen => Person.LastSeenAt is { } at
        ? DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)
        : "nunca";

    public bool IsOwner => Person.IsOwner;

    public bool CanApprove => !IsOwner && Person.State == AccessStates.Pending;

    public bool CanMakeReader => !IsOwner && Person.State == AccessStates.Active && Person.Role == ChatRoles.Operator;

    public bool CanMakeOperator => !IsOwner && Person.State == AccessStates.Active && Person.Role == ChatRoles.Reader;

    public bool CanBlock => !IsOwner && Person.State != AccessStates.Blocked;

    public bool CanUnblock => !IsOwner && Person.State == AccessStates.Blocked;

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
}