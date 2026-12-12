using Avalonia;
using Avalonia.Controls;

namespace IAConector.Desktop.Features.Onboarding;

public sealed partial class PinGateView : UserControl {

    public static readonly StyledProperty<bool> ShowsActionsProperty = AvaloniaProperty.Register<PinGateView, bool>(nameof(ShowsActions), true);

    public PinGateView() {
        InitializeComponent();
    }

    public bool ShowsActions {
        get => GetValue(ShowsActionsProperty);
        set => SetValue(ShowsActionsProperty, value);
    }
}
