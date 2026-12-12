namespace IAConector.Desktop.Features.Shell;

public enum OnboardingSection {
    Bot,
    Owner,
    Group,
    Workspace,
    Claude,
    ManualSetup
}

public sealed record OnboardingRequest(OnboardingSection? Section = null, bool StartOver = false) {

    public static OnboardingRequest Resume { get; } = new();

    public static OnboardingRequest Again { get; } = new(null, true);

    public bool IsShortFlow => Section != null;
}

public sealed class OnboardingClosedEventArgs : EventArgs {

    public OnboardingClosedEventArgs(bool restartRequired) {
        RestartRequired = restartRequired;
    }

    public bool RestartRequired { get; }
}

public interface IOnboardingFlow {
    event EventHandler<OnboardingClosedEventArgs>? Closed;

    void Open(OnboardingRequest request);
}
