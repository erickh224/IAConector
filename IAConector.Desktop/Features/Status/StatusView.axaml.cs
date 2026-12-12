using Avalonia.Controls;
using Avalonia.Interactivity;

namespace IAConector.Desktop.Features.Status;

public sealed partial class StatusView : UserControl {
    public StatusView() {
        InitializeComponent();
    }

    private void OnActionMessageClosed(object? sender, RoutedEventArgs e) {
        if(DataContext is StatusViewModel status) {
            status.DismissActionCommand.Execute(null);
        }
    }
}
