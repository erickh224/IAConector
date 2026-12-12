using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace IAConector.Desktop.Controls;

public sealed class ChecklistItem : TemplatedControl {

    public static readonly StyledProperty<ChecklistState> StateProperty = AvaloniaProperty.Register<ChecklistItem, ChecklistState>(nameof(State));

    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<ChecklistItem, string?>(nameof(Text));

    public static readonly StyledProperty<string?> HintProperty = AvaloniaProperty.Register<ChecklistItem, string?>(nameof(Hint));

    public static readonly StyledProperty<string> OptionalTextProperty = AvaloniaProperty.Register<ChecklistItem, string>(nameof(OptionalText), "opcional");

    public static readonly DirectProperty<ChecklistItem, string?> SuffixProperty =
        AvaloniaProperty.RegisterDirect<ChecklistItem, string?>(nameof(Suffix), item => item.Suffix);

    public static readonly DirectProperty<ChecklistItem, Geometry?> IconProperty =
        AvaloniaProperty.RegisterDirect<ChecklistItem, Geometry?>(nameof(Icon), item => item.Icon);

    private Geometry? _icon;
    private string? _suffix;

    static ChecklistItem() {
        StateProperty.Changed.AddClassHandler<ChecklistItem>((item, _) => item.Refresh());
        TextProperty.Changed.AddClassHandler<ChecklistItem>((item, _) => item.Refresh());
        OptionalTextProperty.Changed.AddClassHandler<ChecklistItem>((item, _) => item.Refresh());
    }

    public ChecklistItem() {
        Refresh();
    }

    public ChecklistState State {
        get => GetValue(StateProperty);
        set => SetValue(StateProperty, value);
    }

    public string? Text {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string? Hint {
        get => GetValue(HintProperty);
        set => SetValue(HintProperty, value);
    }

    public string OptionalText {
        get => GetValue(OptionalTextProperty);
        set => SetValue(OptionalTextProperty, value);
    }

    public string? Suffix {
        get => _suffix;
        private set => SetAndRaise(SuffixProperty, ref _suffix, value);
    }

    public Geometry? Icon {
        get => _icon;
        private set => SetAndRaise(IconProperty, ref _icon, value);
    }

    private void Refresh() {
        PseudoClasses.Set(":pending", State == ChecklistState.Pending);
        PseudoClasses.Set(":active", State == ChecklistState.Active);
        PseudoClasses.Set(":done", State == ChecklistState.Done);
        PseudoClasses.Set(":optional", State == ChecklistState.Optional);
        PseudoClasses.Set(":warning", State == ChecklistState.Warning);
        PseudoClasses.Set(":error", State == ChecklistState.Error);
        Icon = IconResources.Find(State switch {
            ChecklistState.Done => "Icon.CheckmarkCircleFilled",
            ChecklistState.Warning => "Icon.WarningFilled",
            ChecklistState.Error => "Icon.ErrorCircleFilled",
            _ => "Icon.Circle"
        });
        Suffix = State == ChecklistState.Optional ? $" ({OptionalText})" : null;
        AutomationProperties.SetName(this, Text + Suffix);
        AutomationProperties.SetItemStatus(this, State switch {
            ChecklistState.Done => "Listo",
            ChecklistState.Active => "En espera",
            ChecklistState.Optional => "Opcional",
            ChecklistState.Warning => "Con aviso",
            ChecklistState.Error => "Con error",
            _ => "Pendiente"
        });
    }
}
