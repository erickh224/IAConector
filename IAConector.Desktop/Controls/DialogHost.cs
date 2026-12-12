using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Threading;
using IAConector.Desktop.Services;

namespace IAConector.Desktop.Controls;

public sealed class DialogHost : ContentControl {

    public static readonly StyledProperty<ConfirmRequest?> RequestProperty = AvaloniaProperty.Register<DialogHost, ConfirmRequest?>(nameof(Request));

    private ConfirmDialog? _dialog;
    private IInputElement? _returnFocus;

    static DialogHost() {
        RequestProperty.Changed.AddClassHandler<DialogHost>((host, args) => host.OnRequestChanged(args.GetOldValue<ConfirmRequest?>(), args.GetNewValue<ConfirmRequest?>()));
    }

    public ConfirmRequest? Request {
        get => GetValue(RequestProperty);
        set => SetValue(RequestProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e) {
        base.OnApplyTemplate(e);
        _dialog = e.NameScope.Find<ConfirmDialog>("PART_Dialog");
        if(_dialog != null) {
            _dialog.Confirmed += (_, _) => Request?.Complete(true);
            _dialog.Cancelled += (_, _) => Request?.Complete(false);
        }
    }

    private void OnRequestChanged(ConfirmRequest? previous, ConfirmRequest? current) {
        PseudoClasses.Set(":open", current != null);
        if(current != null && previous == null) {
            _returnFocus = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
            Dispatcher.UIThread.Post(() => _dialog?.FocusInitialButton(), DispatcherPriority.Loaded);
        } else if(current == null) {
            var target = _returnFocus;
            _returnFocus = null;
            if(target is InputElement element && element.IsEffectivelyVisible) {
                Dispatcher.UIThread.Post(() => element.Focus(NavigationMethod.Tab), DispatcherPriority.Loaded);
            }
        }
    }
}
