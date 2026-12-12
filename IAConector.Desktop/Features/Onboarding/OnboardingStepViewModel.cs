using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace IAConector.Desktop.Features.Onboarding;

public enum OnboardingStep {
    Welcome,
    Bot,
    StartBot,
    Owner,
    Group,
    Workspace,
    Protect,
    Done
}

public abstract partial class OnboardingStepViewModel : ObservableObject {

    protected OnboardingStepViewModel(OnboardingViewModel flow) {
        Flow = flow;
    }

    public abstract OnboardingStep Kind { get; }

    public abstract string Title { get; }

    public virtual string? Description => null;

    public abstract string? PrimaryText { get; }

    public virtual string? SecondaryText => null;

    public virtual ICommand? SecondaryCommand => null;

    public virtual bool AllowsBack => true;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrimaryCommand))]
    public partial bool IsBusy { get; protected set; }

    protected OnboardingViewModel Flow { get; }

    public virtual Task EnterAsync() {
        return Task.CompletedTask;
    }

    public virtual Task LeaveAsync() {
        return Task.CompletedTask;
    }

    public virtual Task TickAsync() {
        return Task.CompletedTask;
    }

    public virtual Task OnPinUnlockedAsync() {
        return Task.CompletedTask;
    }

    [RelayCommand(CanExecute = nameof(CanRunPrimary))]
    private Task PrimaryAsync() {
        return RunPrimaryAsync();
    }

    protected abstract Task RunPrimaryAsync();

    protected virtual bool CanRunPrimary() {
        return !IsBusy;
    }

    protected void RefreshChrome() {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(PrimaryText));
        OnPropertyChanged(nameof(SecondaryText));
        OnPropertyChanged(nameof(SecondaryCommand));
        PrimaryCommand.NotifyCanExecuteChanged();
        Flow.RefreshChrome();
    }
}
