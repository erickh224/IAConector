using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.Identity.Dtos;
using IAConector.Desktop.Controls;
using IAConector.Desktop.Features.Pin;
using IAConector.Desktop.Services;
using IAConector.Domain.Tools;

namespace IAConector.Desktop.Features.People;

public enum PeopleFilter {
    All,
    Pending,
    Active,
    Blocked
}

public sealed record PeopleServices(IBotChannel Channel, AdminSessionStore Session, IDialogService Dialogs, IToastService Toasts, TimeProvider Time, IUiTicker Ticker);

public sealed partial class PeopleViewModel : ObservableObject, IDisposable {

    public static readonly TimeSpan IdleCheckInterval = TimeSpan.FromSeconds(10);

    private const CompareOptions _searchOptions = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;

    private readonly PeopleServices _services;
    private readonly IDisposable _idleCheck;
    private List<AccessPersonInfo> _everyone = [];

    public PeopleViewModel(PeopleServices services, PinViewModel pin) {
        _services = services;
        Pin = pin;
        Pin.Unlocked += async (_, _) => await OnUnlockedAsync();
        Filters = [
            new SegmentedFilterItem("Todas", PeopleFilter.All),
            new SegmentedFilterItem("Pendientes", PeopleFilter.Pending),
            new SegmentedFilterItem("Activas", PeopleFilter.Active),
            new SegmentedFilterItem("Bloqueadas", PeopleFilter.Blocked)
        ];
        SelectedFilter = Filters[0];
        _idleCheck = services.Ticker.Every(IdleCheckInterval, () => _ = LockIfLapsedAsync());
    }

    public PinViewModel Pin { get; }

    public IReadOnlyList<SegmentedFilterItem> Filters { get; }

    public ObservableCollection<PersonRowViewModel> People { get; } = [];

    [ObservableProperty]
    public partial SegmentedFilterItem SelectedFilter { get; set; }

    public PeopleFilter Filter => SelectedFilter?.Value is PeopleFilter filter ? filter : PeopleFilter.All;

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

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
    public partial int PendingCount { get; private set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [ObservableProperty]
    public partial string EmptyTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string EmptyText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string EmptyIconKey { get; private set; } = "Icon.People";

    [ObservableProperty]
    public partial string Summary { get; private set; } = string.Empty;

    public string IdleNote => _services.Session.IdleTime is { } idle
        ? $"Se bloquea sola tras {(int)idle.TotalMinutes} min sin uso"
        : "Se bloquea sola tras un rato sin uso";

    public async Task ActivateAsync() {
        if(_services.Session.IsOpen && !_services.Session.HasLapsed()) {
            IsUnlocked = true;
            await RefreshAsync();
            return;
        }

        await LockAsync(null);
    }

    public void ShowPending() {
        SearchText = string.Empty;
        SelectedFilter = Filters.Single(f => Equals(f.Value, PeopleFilter.Pending));
    }

    public void Dispose() {
        _idleCheck.Dispose();
    }

    [RelayCommand]
    private async Task RefreshAsync() {
        if(_services.Session.Token is not { } token) {
            await LockAsync(null);
            return;
        }

        _services.Session.Touch();
        Busy = true;
        try {
            var result = await _services.Channel.ListPeopleAsync(token);
            if(result.Value is { } people) {
                _everyone = people.ToList();
                Message = null;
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

    [RelayCommand]
    private void ClearSearch() {
        SearchText = string.Empty;
    }

    partial void OnSelectedFilterChanged(SegmentedFilterItem value) {
        if(value is null) {
            SelectedFilter = Filters[0];
            return;
        }

        OnPropertyChanged(nameof(Filter));
        ApplyFilter();
    }

    partial void OnSearchTextChanged(string value) {
        ApplyFilter();
    }

    private async Task ChangeAsync(PersonRowViewModel row, AccessAction change, string? role) {
        if(_services.Session.Token is not { } token) {
            await LockAsync(null);
            return;
        }

        if(row.IsOwner) {
            Show("Los dueños vienen de la configuración y no se cambian aquí.", failed: true);
            return;
        }

        if(change == AccessAction.Block && !await ConfirmBlockAsync(row)) {
            return;
        }

        _services.Session.Touch();
        Busy = true;
        try {
            var result = await _services.Channel.ChangeAccessAsync(token, change, row.Person.Id, role);
            if(result.Value is { } changed) {
                Replace(changed);
                Message = null;
                _services.Toasts.Show(Done(change, row.Name, changed));
                return;
            }

            if(result.Error is { Code: LocalControlErrorCodes.Unchanged } unchanged) {
                _services.Toasts.Show($"{row.Name}: {unchanged.Message}", MessageSeverity.Info);
                return;
            }

            await ShowErrorAsync(result.Error!);
        } finally {
            Busy = false;
        }
    }

    private Task<bool> ConfirmBlockAsync(PersonRowViewModel row) {
        return _services.Dialogs.ConfirmAsync(new ConfirmRequest(
            $"¿Bloqueas a {row.Name}?",
            "No podrá usar el bot hasta que la desbloquees.",
            "Bloquear",
            isDestructive: true));
    }

    private static string Done(AccessAction change, string name, AccessPersonInfo changed) {
        var role = changed.Role == ChatRoles.Operator ? "operador" : "lector";
        return change switch {
            AccessAction.Approve => $"Aprobaste a {name} como {role}",
            AccessAction.ChangeRole => $"{name} ahora es {role}",
            AccessAction.Block => $"Bloqueaste a {name}",
            _ => changed.State == AccessStates.Active ? $"Desbloqueaste a {name}" : $"Desbloqueaste a {name}: su solicitud vuelve a pendientes"
        };
    }

    private async Task OnUnlockedAsync() {
        IsUnlocked = true;
        Message = null;
        OnPropertyChanged(nameof(IdleNote));
        await RefreshAsync();
    }

    private async Task LockIfLapsedAsync() {
        if(IsUnlocked && _services.Session.HasLapsed()) {
            await LockAsync("La sesión se cerró por inactividad. Ingresa el PIN otra vez.");
        }
    }

    private async Task LockAsync(string? reason) {
        IsUnlocked = false;
        _everyone = [];
        People.Clear();
        Message = null;
        if(_services.Session.Close() is { } token) {
            await _services.Channel.EndSessionAsync(token);
        }

        await Pin.LoadAsync(reason);
    }

    private async Task ShowErrorAsync(LocalControlError error) {
        if(error.Code == LocalControlErrorCodes.Unauthorized) {
            _services.Session.Close();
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
        var matching = _everyone.Where(Matches).ToList();
        Count(PeopleFilter.All, matching.Count);
        Count(PeopleFilter.Pending, matching.Count(p => !p.IsOwner && p.State == AccessStates.Pending));
        Count(PeopleFilter.Active, matching.Count(p => p.State == AccessStates.Active));
        Count(PeopleFilter.Blocked, matching.Count(p => !p.IsOwner && p.State == AccessStates.Blocked));
        PendingCount = _everyone.Count(p => !p.IsOwner && p.State == AccessStates.Pending);

        var shown = matching.Where(p => Filter switch {
            PeopleFilter.Pending => !p.IsOwner && p.State == AccessStates.Pending,
            PeopleFilter.Active => p.State == AccessStates.Active,
            PeopleFilter.Blocked => !p.IsOwner && p.State == AccessStates.Blocked,
            _ => true
        }).OrderBy(Rank).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var now = _services.Time.GetUtcNow();
        People.Clear();
        foreach(var person in shown) {
            People.Add(new PersonRowViewModel(person, now, ChangeAsync));
        }

        HasOwners = shown.Any(p => p.IsOwner);
        IsEmpty = shown.Count == 0;
        DescribeEmpty();
        Summary = _everyone.Count == 0
            ? "Todavía no hay nadie registrado."
            : $"{shown.Count} de {_everyone.Count} personas · {PendingCount} pendientes";
    }

    private void DescribeEmpty() {
        if(!string.IsNullOrWhiteSpace(SearchText)) {
            (EmptyIconKey, EmptyTitle, EmptyText) = ("Icon.Search", $"Nadie coincide con «{SearchText.Trim()}»", "Prueba con otro nombre o @usuario.");
            return;
        }

        (EmptyIconKey, EmptyTitle, EmptyText) = Filter switch {
            PeopleFilter.Pending => ("Icon.PersonAdd", "No hay solicitudes pendientes",
                "Cuando alguien le escriba al bot por primera vez, aparecerá aquí."),
            PeopleFilter.Active => ("Icon.People", "Nadie tiene acceso todavía",
                "Aprueba una solicitud pendiente para que esa persona pueda usar el bot."),
            PeopleFilter.Blocked => ("Icon.LockClosed", "No hay personas bloqueadas",
                "Las personas que bloquees aparecen aquí y puedes devolverles el acceso cuando quieras."),
            _ => ("Icon.People", "Todavía no hay nadie",
                "Cuando alguien le escriba al bot por primera vez, aparecerá aquí como pendiente.")
        };
    }

    private bool Matches(AccessPersonInfo person) {
        var query = SearchText.Trim().TrimStart('@');
        if(query.Length == 0) {
            return true;
        }

        var compare = CultureInfo.InvariantCulture.CompareInfo;
        return (person.Name is { } name && compare.IndexOf(name, query, _searchOptions) >= 0)
            || (person.Username is { } username && compare.IndexOf(username, query, _searchOptions) >= 0);
    }

    private void Count(PeopleFilter filter, int count) {
        Filters.Single(f => Equals(f.Value, filter)).Count = count;
    }

    private static int Rank(AccessPersonInfo person) {
        if(person.IsOwner) {
            return 3;
        }

        return person.State switch {
            AccessStates.Pending => 0,
            AccessStates.Active => 1,
            _ => 2
        };
    }

    private void Show(string message, bool failed) {
        Message = message;
        MessageFailed = failed;
    }
}
