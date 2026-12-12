using Avalonia;
using Avalonia.Controls;
using IAConector.Desktop.Controls;

namespace IAConector.Desktop.Features.Shell;

public sealed partial class MainWindow : Window {

    public MainWindow() {
        InitializeComponent();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e) {
        base.OnSizeChanged(e);
        var width = e.NewSize.Width;
        Rail.IsCompact = width < WizardFrame.WideWidth;
        Page.Margin = width < WizardFrame.CompactWidth ? new Thickness(16, 16, 16, 0) : width < WizardFrame.WideWidth ? new Thickness(24, 24, 24, 0) : new Thickness(32, 28, 32, 0);
    }
}
