using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace IAConector.Desktop.Controls;

public sealed class Toast : TemplatedControl {

    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<Toast, string?>(nameof(Text));

    public static readonly StyledProperty<MessageSeverity> SeverityProperty = AvaloniaProperty.Register<Toast, MessageSeverity>(nameof(Severity), MessageSeverity.Success);

    public static readonly DirectProperty<Toast, Geometry?> IconProperty = AvaloniaProperty.RegisterDirect<Toast, Geometry?>(nameof(Icon), toast => toast.Icon);

    private Geometry? _icon;

    static Toast() {
        SeverityProperty.Changed.AddClassHandler<Toast>((toast, _) => toast.Refresh());
        TextProperty.Changed.AddClassHandler<Toast>((toast, _) => toast.Refresh());
    }

    public Toast() {
        Refresh();
    }

    public string? Text {
        get => GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public MessageSeverity Severity {
        get => GetValue(SeverityProperty);
        set => SetValue(SeverityProperty, value);
    }

    public Geometry? Icon {
        get => _icon;
        private set => SetAndRaise(IconProperty, ref _icon, value);
    }

    private void Refresh() {
        PseudoClasses.Set(":info", Severity == MessageSeverity.Info);
        PseudoClasses.Set(":success", Severity == MessageSeverity.Success);
        PseudoClasses.Set(":warning", Severity == MessageSeverity.Warning);
        PseudoClasses.Set(":error", Severity == MessageSeverity.Error);
        Icon = IconResources.Find(Severity switch {
            MessageSeverity.Success => "Icon.CheckmarkCircleFilled",
            MessageSeverity.Warning => "Icon.WarningFilled",
            MessageSeverity.Error => "Icon.ErrorCircleFilled",
            _ => "Icon.InfoFilled"
        });
        AutomationProperties.SetName(this, Text);
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
    }
}

public sealed class ToastHost : TemplatedControl {

    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty = AvaloniaProperty.Register<ToastHost, IEnumerable?>(nameof(ItemsSource));

    public IEnumerable? ItemsSource {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }
}
