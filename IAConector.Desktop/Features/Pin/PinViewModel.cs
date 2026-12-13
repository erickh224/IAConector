using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IAConector.Abstractions.LocalControl;
using IAConector.Application.Modules.LocalAdmin;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Features.Pin;

public sealed partial class PinViewModel : ObservableObject, IDisposable {

    private readonly IBotChannel _channel;
    private readonly AdminSessionStore _session;
    private readonly TimeProvider _time;
    private readonly IDisposable _countdown;
    private DateTimeOffset? _lockedUntil;

    public PinViewModel(IBotChannel channel, AdminSessionStore session, TimeProvider time, IUiTicker ticker) {
        _channel = channel;
        _session = session;
        _time = time;
        _countdown = ticker.Every(TimeSpan.FromSeconds(1), UpdateLockout);
    }

    public event EventHandler? Unlocked;

    public const string ResetHint = "¿Lo olvidaste? Bórralo desde una terminal y crea otro:";

    public static string PinRule => $"De {AdminPinFile.MinPinLength} a {AdminPinFile.MaxPinLength} dígitos, solo números.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnlocking))]
    public partial bool IsCreating { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnlocking))]
    public partial bool IsReady { get; private set; }

    public bool IsUnlocking => IsReady && !IsCreating;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand), nameof(CreateCommand))]
    public partial string Pin { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    public partial string PinConfirmation { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? Message { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLockedOut))]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand))]
    public partial string? LockoutMessage { get; private set; }

    public bool IsLockedOut => LockoutMessage != null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(UnlockCommand), nameof(CreateCommand))]
    public partial bool Busy { get; private set; }

    public async Task LoadAsync(string? reason = null) {
        Clear();
        IsReady = false;
        Message = reason;
        var state = await _channel.GetPinStateAsync();
        if(state.Value is not { } pin) {
            Message = state.Error!.Message;
            return;
        }

        IsCreating = !pin.Configured;
        IsReady = true;
        SetLockout(pin.LockedUntil);
    }

    public void Dispose() {
        _countdown.Dispose();
    }

    [RelayCommand(CanExecute = nameof(CanUnlock))]
    private async Task UnlockAsync() {
        var pin = Pin;
        Clear();
        if(!AdminPinFile.IsValidPin(pin)) {
            Message = $"El PIN tiene {PinRule.ToLowerInvariant()}";
            return;
        }

        Busy = true;
        try {
            Handle(await _channel.UnlockAsync(pin));
        } finally {
            Busy = false;
        }
    }

    private bool CanUnlock() => !Busy && !IsLockedOut && Pin.Length > 0;

    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync() {
        var pin = Pin;
        var confirmation = PinConfirmation;
        Clear();
        if(!AdminPinFile.IsValidPin(pin)) {
            Message = $"El PIN debe tener entre {AdminPinFile.MinPinLength} y {AdminPinFile.MaxPinLength} dígitos, solo números.";
            return;
        }

        if(pin != confirmation) {
            Message = "Los dos PIN no coinciden: no cambié nada.";
            return;
        }

        Busy = true;
        try {
            Handle(await _channel.CreatePinAsync(pin));
        } finally {
            Busy = false;
        }
    }

    private bool CanCreate() => !Busy && Pin.Length > 0 && PinConfirmation.Length > 0;

    private void Handle(ChannelResult<AdminSessionInfo> result) {
        if(result.Value is { } session) {
            _session.Open(session);
            Message = null;
            Unlocked?.Invoke(this, EventArgs.Empty);
            return;
        }

        var error = result.Error!;
        switch(error.Code) {
            case LocalControlErrorCodes.PinLocked:
                Message = null;
                SetLockout(_time.GetUtcNow().AddSeconds(error.RetryAfterSeconds ?? 60));
                return;
            case LocalControlErrorCodes.PinNotSet:
                IsCreating = true;
                break;
            case LocalControlErrorCodes.PinAlreadySet:
                IsCreating = false;
                break;
        }

        Message = error.Message;
    }

    private void SetLockout(DateTimeOffset? until) {
        _lockedUntil = until;
        UpdateLockout();
    }

    private void UpdateLockout() {
        if(_lockedUntil is not { } until) {
            LockoutMessage = null;
            return;
        }

        var left = until - _time.GetUtcNow();
        if(left <= TimeSpan.Zero) {
            _lockedUntil = null;
            LockoutMessage = null;
            return;
        }

        var text = left.TotalHours >= 1 ? $"{(int)left.TotalHours} h {left.Minutes:00} min" : $"{(int)left.TotalMinutes}:{left.Seconds:00}";
        LockoutMessage = $"Hubo demasiados PIN incorrectos. Espera {text} antes de probar de nuevo.";
    }

    private void Clear() {
        Pin = string.Empty;
        PinConfirmation = string.Empty;
    }
}