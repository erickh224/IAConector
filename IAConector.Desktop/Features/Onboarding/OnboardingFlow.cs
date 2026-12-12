namespace IAConector.Desktop.Features.Onboarding;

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

public interface IOnboardingFlow {
    event EventHandler<OnboardingClosedEventArgs>? Closed;

    event EventHandler? ManualSetupRequested;

    void Open(OnboardingRequest request);

    void Pause();

    void Continue();
}
