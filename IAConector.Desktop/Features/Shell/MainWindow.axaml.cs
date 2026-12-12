using Avalonia;
using Avalonia.Controls;

namespace IAConector.Desktop.Features.Shell;

public sealed partial class MainWindow : Window {

    public MainWindow() {
        InitializeComponent();
    }

    protected override void OnOpened(EventArgs e) {
        base.OnOpened(e);
        FitToScreen();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e) {
        base.OnSizeChanged(e);
        var layout = ShellViewModel.LayoutFor(e.NewSize.Width);
        (DataContext as ShellViewModel)?.UpdateLayout(e.NewSize.Width);
        Rail.IsCompact = layout != ShellLayout.Wide;
        Rail.ShowsCompactLabels = layout == ShellLayout.Medium;
        Page.Margin = layout switch {
            ShellLayout.Compact => new Thickness(16, 16, 16, 0),
            ShellLayout.Medium => new Thickness(24, 24, 24, 0),
            _ => new Thickness(32, 28, 32, 0)
        };
    }

    private void FitToScreen() {
        if(WindowState != WindowState.Normal || Screens.ScreenFromWindow(this) is not { } screen) {
            return;
        }

        var area = screen.WorkingArea;
        var scaling = screen.Scaling;
        var size = ShellViewModel.FitToWorkArea(new Size(Width, Height), new Size(area.Width / scaling, area.Height / scaling));
        if(Math.Abs(size.Width - Width) < 1 && Math.Abs(size.Height - Height) < 1) {
            return;
        }

        Width = size.Width;
        Height = size.Height;
        Position = new PixelPoint(
            area.X + (int)((area.Width - size.Width * scaling) / 2),
            area.Y + (int)((area.Height - size.Height * scaling) / 2));
    }
}
