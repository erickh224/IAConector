using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using IAConector.Desktop.Controls;

namespace IAConector.Desktop.Features.Shell;

public sealed partial class MainWindow : Window {

    private bool _railMovedByArrowKeys;

    public MainWindow() {
        InitializeComponent();
        Page.PropertyChanged += (_, e) => {
            if(e.Property == ContentProperty) {
                FocusPageTitleSoon();
            }
        };
        Dashboard.PropertyChanged += (_, e) => {
            if(e.Property == IsVisibleProperty && Dashboard.IsVisible) {
                FocusPageTitleSoon();
            }
        };
        Rail.AddHandler(KeyDownEvent, (_, e) => _railMovedByArrowKeys = IsListNavigationKey(e.Key), RoutingStrategies.Tunnel, handledEventsToo: true);
        Rail.AddHandler(PointerPressedEvent, (_, _) => _railMovedByArrowKeys = false, RoutingStrategies.Tunnel, handledEventsToo: true);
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
        Page.Classes.Set("compact", layout == ShellLayout.Compact);
        Page.Classes.Set("medium", layout == ShellLayout.Medium);
    }

    private static bool IsListNavigationKey(Key key) {
        return key is Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End or Key.PageUp or Key.PageDown;
    }

    private void FocusPageTitleSoon() {
        Dispatcher.UIThread.Post(FocusPageTitle, DispatcherPriority.Loaded);
    }

    private void FocusPageTitle() {
        if(!Dashboard.IsEffectivelyVisible || (_railMovedByArrowKeys && Rail.IsKeyboardFocusWithin)) {
            return;
        }

        PageTitle.FocusIn(Page);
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
