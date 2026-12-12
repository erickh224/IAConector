using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.People;

public enum PeopleFilter {
    All,
    Pending,
    Active,
    Blocked
}

public sealed record PeopleFilterOption(PeopleFilter Filter, string Label);

public sealed partial class PeopleViewModel : ObservableObject, IDisposable {

    public static readonly TimeSpan IdleCheckInterval = TimeSpan.FromSeconds(10);

    private readonly IBotChannel _channel;
    private readonly AdminSessionStore _session;
    private readonly IDisposable _idleCheck;
    private List<AccessPersonInfo> _everyone = [];

    public PeopleViewModel(IBotChannel channel, AdminSessionStore session, PinViewModel pin, IUiTicker ticker) {
        _channel = channel;
        _session = session;
        Pin = pin;
        Pin.Unlocked += async (_, _) => await OnUnlockedAsync();
        SelectedFilter = Filters[0];
        _idleCheck = ticker.Every(IdleCheckInterval, () => _ = LockIfLapsedAsync());
    }

    public PinViewModel Pin { get; }

    public IReadOnlyList<PeopleFilterOption> Filters { get; } = [
        new(PeopleFilter.All, "Todas"),
        new(PeopleFilter.Pending, "Pendientes"),
        new(PeopleFilter.Active, "Activas"),
        new(PeopleFilter.Blocked, "Bloqueadas")
    ];

    public ObservableCollection<PersonRowViewModel> People { get; } = [];

    [ObservableProperty]
    public partial PeopleFilterOption SelectedFilter { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLocked))]
    public partial bool IsUnlocked { get; private set; }

    public bool IsLocked => !IsUnlocked;

    [ObservableProperty]
    public partial string? Message { get; private set; }

    [ObservableProperty]
    public partial bool MessageFailed { get; private set; }

    [ObservableProperty]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    public partial bool HasOwners { get; private set; }

    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    public async Task ActivateAsync() {
        if(_session.IsOpen && !_session.HasLapsed()) {
            IsUnlocked = true;
            await RefreshAsync();
            return;
        }

        await LockAsync(null);
    }

    public void Dispose() {
        _idleCheck.Dispose();
    }

    [RelayCommand]
    private async Task RefreshAsync() {
        if(_session.Token is not { } token) {
            await LockAsync(null);
            return;
        }

        _session.Touch();
        Busy = true;
        try {
            var result = await _channel.ListPeopleAsync(token);
            if(result.Value is { } people) {
                _everyone = people.ToList();
                ApplyFilter();
                return;
            }

            await ShowErrorAsync(result.Error!);
        } finally {
            Busy = false;
        }
    }

    [RelayCommand]
    private Task LockNowAsync() {
        return LockAsync("Bloqueado. Ingresa el PIN para volver a administrar.");
    }

    partial void OnSelectedFilterChanged(PeopleFilterOption value) {
        ApplyFilter();
    }

    private async Task ChangeAsync(PersonRowViewModel row, AccessAction change, string? role) {
        if(_session.Token is not { } token) {
            await LockAsync(null);
            return;
        }

        if(row.IsOwner) {
            Show("Los owners de la configuración no se cambian desde aquí.", failed: true);
            return;
        }

        _session.Touch();
        Busy = true;
        try {
            var result = await _channel.ChangeAccessAsync(token, change, row.Person.Id, role);
            if(result.Value is { } changed) {
                Replace(changed);
                Show($"{LocalAdminText.ChangeDone(OperationOf(change), changed)} Los owners reciben un aviso en Telegram.", failed: false);
                return;
            }

            if(result.Error is { Code: LocalControlErrorCodes.Unchanged } unchanged) {
                Show($"{LocalAdminText.Display(row.Person)}: {unchanged.Message}", failed: false);
                return;
            }

            await ShowErrorAsync(result.Error!);
        } finally {
            Busy = false;
        }
    }

    private async Task OnUnlockedAsync() {
        IsUnlocked = true;
        Message = null;
        await RefreshAsync();
    }

    private async Task LockIfLapsedAsync() {
        if(IsUnlocked && _session.HasLapsed()) {
            await LockAsync("La sesión se cerró por inactividad. Ingresa el PIN otra vez.");
        }
    }

    private async Task LockAsync(string? reason) {
        IsUnlocked = false;
        _everyone = [];
        People.Clear();
        Message = null;
        if(_session.Close() is { } token) {
            await _channel.EndSessionAsync(token);
        }

        await Pin.LoadAsync(reason);
    }

    private async Task ShowErrorAsync(LocalControlError error) {
        if(error.Code == LocalControlErrorCodes.Unauthorized) {
            _session.Close();
            await LockAsync(error.Message);
            return;
        }

        Show(error.Message, failed: true);
    }

    private void Replace(AccessPersonInfo changed) {
        var index = _everyone.FindIndex(p => p.Id == changed.Id);
        if(index >= 0) {
            _everyone[index] = changed;
        }

        ApplyFilter();
    }

    private void ApplyFilter() {
        var shown = _everyone.Where(p => SelectedFilter.Filter switch {
            PeopleFilter.Pending => p.State == AccessStates.Pending,
            PeopleFilter.Active => p.State == AccessStates.Active,
            PeopleFilter.Blocked => p.State == AccessStates.Blocked,
            _ => true
        }).ToList();
        People.Clear();
        foreach(var person in shown) {
            People.Add(new PersonRowViewModel(person, ChangeAsync));
        }

        HasOwners = shown.Any(p => p.IsOwner);
        Summary = _everyone.Count == 0
            ? "Todavía no hay nadie registrado."
            : $"{shown.Count} de {_everyone.Count} personas · {_everyone.Count(p => p.State == AccessStates.Pending)} pendientes";
    }

    private void Show(string message, bool failed) {
        Message = message;
        MessageFailed = failed;
    }

    private static string OperationOf(AccessAction change) {
        return change switch {
            AccessAction.Block => LocalControlOperations.AccessBlock,
            AccessAction.Unblock => LocalControlOperations.AccessUnblock,
            AccessAction.Approve => LocalControlOperations.AccessApprove,
            _ => LocalControlOperations.AccessRole
        };
    }
}