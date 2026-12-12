using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;

namespace IAConector.Desktop.Controls;

public sealed class ConfirmDialog : TemplatedControl {

    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<ConfirmDialog, string?>(nameof(Title));

    public static readonly StyledProperty<string?> MessageProperty = AvaloniaProperty.Register<ConfirmDialog, string?>(nameof(Message));

    public static readonly StyledProperty<string?> ConfirmTextProperty = AvaloniaProperty.Register<ConfirmDialog, string?>(nameof(ConfirmText));

    public static readonly StyledProperty<string> CancelTextProperty = AvaloniaProperty.Register<ConfirmDialog, string>(nameof(CancelText), "Cancelar");

    public static readonly StyledProperty<bool> IsDestructiveProperty = AvaloniaProperty.Register<ConfirmDialog, bool>(nameof(IsDestructive));

    private Button? _confirm;
    private Button? _confirmDestructive;
    private Button? _cancel;

    static ConfirmDialog() {
        IsDestructiveProperty.Changed.AddClassHandler<ConfirmDialog>((dialog, _) => dialog.PseudoClasses.Set(":destructive", dialog.IsDestructive));
        TitleProperty.Changed.AddClassHandler<ConfirmDialog>((dialog, _) => AutomationProperties.SetName(dialog, dialog.Title));
        KeyboardNavigation.TabNavigationProperty.OverrideDefaultValue<ConfirmDialog>(KeyboardNavigationMode.Cycle);
    }

    public event EventHandler? Confirmed;

    public event EventHandler? Cancelled;

    public string? Title {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Message {
        get => GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }

    public string? ConfirmText {
        get => GetValue(ConfirmTextProperty);
        set => SetValue(ConfirmTextProperty, value);
    }

    public string CancelText {
        get => GetValue(CancelTextProperty);
        set => SetValue(CancelTextProperty, value);
    }

    public bool IsDestructive {
        get => GetValue(IsDestructiveProperty);
        set => SetValue(IsDestructiveProperty, value);
    }

    public void FocusInitialButton() {
        (IsDestructive ? _cancel : _confirm)?.Focus(NavigationMethod.Tab);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e) {
        base.OnApplyTemplate(e);
        _confirm = e.NameScope.Find<Button>("PART_Confirm");
        _confirmDestructive = e.NameScope.Find<Button>("PART_ConfirmDestructive");
        _cancel = e.NameScope.Find<Button>("PART_Cancel");
        foreach(var confirm in new[] { _confirm, _confirmDestructive }.OfType<Button>()) {
            confirm.Click += (_, _) => Confirmed?.Invoke(this, EventArgs.Empty);
        }

        if(_cancel != null) {
            _cancel.Click += (_, _) => Cancelled?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        base.OnKeyDown(e);
        if(e.Key == Key.Escape) {
            e.Handled = true;
            Cancelled?.Invoke(this, EventArgs.Empty);
        }
    }
}
